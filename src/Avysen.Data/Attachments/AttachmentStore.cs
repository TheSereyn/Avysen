using System.Security.Cryptography;
using Avysen.Core.Attachments;
using Avysen.Core.Pages;
using Avysen.Data.Database;
using Avysen.Data.Records;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Attachments;

public sealed class AttachmentStore(IDbContextFactory<AvysenDbContext> contextFactory, AttachmentFolder folder, TimeProvider time) : IAttachmentStore
{
    private const int BufferSize = 81920;

    public async Task<StoredFile> WriteAsync(Stream content, long maxBytes, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(folder.IncomingPath);
        var incoming = Path.Combine(folder.IncomingPath, Guid.NewGuid().ToString("N"));
        try
        {
            var (hash, size, header) = await CopyAsync(content, incoming, maxBytes, cancellationToken);
            var final = folder.PathOf(hash);

            // A file already there with the same bytes is kept. One that no longer matches its name, which
            // only damage could cause, is replaced by the new copy.
            if (File.Exists(final) && await HashOfAsync(final, cancellationToken) == hash)
            {
                File.Delete(incoming);
            }
            else
            {
                File.Move(incoming, final, overwrite: true);
            }

            // Read back what is in place, so a page never refers to bytes that didn't reach the disk whole.
            if (await HashOfAsync(final, cancellationToken) != hash)
            {
                throw new IOException("An attachment didn't read back as it was written.");
            }

            // Written now, even when the bytes were already there, so cleaning up leaves it for a day.
            File.SetLastWriteTimeUtc(final, time.GetUtcNow().UtcDateTime);

            return new StoredFile(hash, size, header);
        }
        finally
        {
            File.Delete(incoming);
        }
    }

    public async Task AddAsync(Attachment attachment, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.Attachments.Add(attachment);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<Attachment?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Attachments.IncludingArchived().IncludingDeleted().AsNoTracking()
            .SingleOrDefaultAsync(attachment => attachment.Id == id, cancellationToken);
    }

    public Stream? OpenRead(string hash)
    {
        try
        {
            return new FileStream(folder.PathOf(hash), FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<Attachment>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Attachments.IgnoreQueryFilters().AsNoTracking().ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<Guid>> ListUsedAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var used = await context.Links.IgnoreQueryFilters()
            .Where(link => link.TargetKind == RecordKind.Attachment)
            .Select(link => link.TargetId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return used.ToHashSet();
    }

    public IReadOnlyList<AttachmentFile> ListFiles()
    {
        // Only files named as attachments are: anything else in the folder isn't Avysen's to remove.
        var stored = Directory.Exists(folder.Path)
            ? Directory.EnumerateFiles(folder.Path)
                .Where(path => AttachmentFolder.IsHash(Path.GetFileName(path)))
                .Select(path => new AttachmentFile(Path.GetFileName(path), Incoming: false, WrittenAt(path)))
            : [];
        var incoming = Directory.Exists(folder.IncomingPath)
            ? Directory.EnumerateFiles(folder.IncomingPath).Select(path => new AttachmentFile(Path.GetFileName(path), Incoming: true, WrittenAt(path)))
            : [];
        return [.. stored, .. incoming];
    }

    public async Task<int> RemoveUnusedAsync(IReadOnlyCollection<Attachment> attachments, CancellationToken cancellationToken = default)
    {
        if (attachments.Count == 0)
        {
            return 0;
        }

        var ids = attachments.Select(attachment => attachment.Id).ToList();
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Attachments.IgnoreQueryFilters()
            .Where(attachment => ids.Contains(attachment.Id)
                && !context.Links.IgnoreQueryFilters().Any(link => link.TargetKind == RecordKind.Attachment && link.TargetId == attachment.Id))
            .ExecuteDeleteAsync(cancellationToken);
    }

    public int RemoveFiles(IReadOnlyCollection<AttachmentFile> files, DateTimeOffset writtenBefore)
    {
        var removed = 0;
        foreach (var file in files)
        {
            var path = file.Incoming ? Path.Combine(folder.IncomingPath, Path.GetFileName(file.Name)) : folder.PathOf(file.Name);
            try
            {
                if (File.Exists(path) && WrittenAt(path) < writtenBefore)
                {
                    File.Delete(path);
                    removed++;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Open elsewhere, or not ours to remove: the next cleanup tries again.
            }
        }

        return removed;
    }

    private static DateTimeOffset WrittenAt(string path) => new(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);

    private static async Task<(string Hash, long Size, byte[] Header)> CopyAsync(Stream content, string path, long maxBytes, CancellationToken cancellationToken)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var header = new byte[AttachmentTypes.HeaderLength];
        var headerLength = 0;
        long size = 0;
        var buffer = new byte[BufferSize];
        await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
        {
            int read;
            while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
            {
                size += read;
                if (size > maxBytes)
                {
                    throw new AttachmentTooLargeException();
                }

                var forHeader = Math.Min(read, header.Length - headerLength);
                buffer.AsSpan(0, forHeader).CopyTo(header.AsSpan(headerLength));
                headerLength += forHeader;
                sha.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }

            // On the disk, not only in the system's cache, before the file is moved into place.
            await file.FlushAsync(cancellationToken);
            file.Flush(flushToDisk: true);
        }

        return (Convert.ToHexStringLower(sha.GetHashAndReset()), size, header[..headerLength]);
    }

    private static async Task<string> HashOfAsync(string path, CancellationToken cancellationToken)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancellationToken));
    }
}
