using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Avysen.Data.Backups;

/// <summary>
/// Writes backup archives and checks them against their manifest (decision 0016). An archive may
/// come from anywhere the user chooses, so reading one trusts nothing in it until it is checked:
/// file names must be plain relative paths, sizes are enforced while reading, and no file may be
/// missing from the archive or the manifest.
/// </summary>
public static partial class BackupArchive
{
    /// <summary>The database's name inside an archive.</summary>
    public const string DatabaseEntry = "avysen.db";

    /// <summary>The folder attachments are in, in an archive as in the data directory.</summary>
    public const string AttachmentsFolder = "attachments";

    // Enough for some hundred thousand attachments.
    private const int MaxManifestBytes = 64 * 1024 * 1024;

    /// <summary>The size and SHA-256 of a file, as a manifest records them.</summary>
    public static async Task<BackupFile> DescribeAsync(string entryPath, string filePath, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return new BackupFile(entryPath, stream.Length, Convert.ToHexStringLower(hash));
    }

    /// <summary>Writes an archive holding the manifest and the files it lists, read from <paramref name="sources"/> by entry path.</summary>
    public static async Task WriteAsync(string archivePath, BackupManifest manifest, IReadOnlyDictionary<string, string> sources, CancellationToken cancellationToken)
    {
        await using var file = new FileStream(archivePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await using (var archive = await ZipArchive.CreateAsync(file, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancellationToken))
        {
            var manifestEntry = archive.CreateEntry(BackupManifest.FileName, CompressionLevel.Optimal);
            await using (var stream = await manifestEntry.OpenAsync(cancellationToken))
            {
                await stream.WriteAsync(Encoding.UTF8.GetBytes(manifest.ToJson()), cancellationToken);
            }

            foreach (var described in manifest.Files)
            {
                var entry = archive.CreateEntry(described.Path, await IsCompressedAsync(sources[described.Path], cancellationToken) ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
                await using var stream = await entry.OpenAsync(cancellationToken);
                await using var source = File.OpenRead(sources[described.Path]);
                await source.CopyToAsync(stream, cancellationToken);
            }
        }

        await file.FlushAsync(cancellationToken);
        file.Flush(flushToDisk: true);
    }

    /// <summary>Reads an archive's manifest and checks every file in it against the manifest.</summary>
    /// <exception cref="InvalidDataException">The archive isn't a backup, or doesn't match its manifest.</exception>
    public static Task<BackupManifest> VerifyAsync(string archivePath, CancellationToken cancellationToken) =>
        ReadAsync(archivePath, extractTo: null, cancellationToken);

    /// <summary>Checks an archive like <see cref="VerifyAsync"/>, writing its files into <paramref name="folder"/> as they are checked.</summary>
    /// <exception cref="InvalidDataException">The archive isn't a backup, or doesn't match its manifest.</exception>
    public static Task<BackupManifest> ExtractAsync(string archivePath, string folder, CancellationToken cancellationToken) =>
        ReadAsync(archivePath, folder, cancellationToken);

    private static async Task<BackupManifest> ReadAsync(string archivePath, string? extractTo, CancellationToken cancellationToken)
    {
        await using var file = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        ZipArchive archive;
        try
        {
            archive = await ZipArchive.CreateAsync(file, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: null, cancellationToken);
        }
        catch (InvalidDataException)
        {
            throw new InvalidDataException("The file isn't a backup archive.");
        }

        await using (archive)
        {
            var manifest = await ReadManifestAsync(archive, cancellationToken);

            var listed = manifest.Files.Select(described => described.Path).ToHashSet(StringComparer.Ordinal);
            if (listed.Count != manifest.Files.Count || !listed.Contains(DatabaseEntry) || manifest.Files.Any(described => !IsSafePath(described.Path)))
            {
                throw new InvalidDataException("The backup's manifest doesn't list its files properly.");
            }

            var entries = archive.Entries.Where(entry => entry.FullName != BackupManifest.FileName).ToList();
            if (entries.Count != listed.Count || entries.Any(entry => !listed.Contains(entry.FullName)))
            {
                throw new InvalidDataException("The backup holds files its manifest doesn't list.");
            }

            foreach (var described in manifest.Files)
            {
                var entry = entries.Single(candidate => candidate.FullName == described.Path);
                await CheckEntryAsync(entry, described, extractTo is null ? null : Path.Combine(extractTo, described.Path), cancellationToken);
            }

            return manifest;
        }
    }

    private static async Task<BackupManifest> ReadManifestAsync(ZipArchive archive, CancellationToken cancellationToken)
    {
        var entry = archive.GetEntry(BackupManifest.FileName) ?? throw new InvalidDataException("The file isn't a backup archive: it has no manifest.");
        if (entry.Length > MaxManifestBytes)
        {
            throw new InvalidDataException("The backup's manifest is too large.");
        }

        // Read no more than the limit, whatever the archive says the size is.
        await using var stream = await entry.OpenAsync(cancellationToken);
        using var bytes = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (bytes.Length + read > MaxManifestBytes)
            {
                throw new InvalidDataException("The backup's manifest is too large.");
            }

            bytes.Write(buffer, 0, read);
        }

        BackupManifest manifest;
        try
        {
            manifest = BackupManifest.FromJson(Encoding.UTF8.GetString(bytes.GetBuffer(), 0, (int)bytes.Length));
        }
        catch (JsonException)
        {
            throw new InvalidDataException("The backup's manifest can't be read.");
        }

        if (manifest.Format > BackupManifest.CurrentFormat)
        {
            throw new InvalidDataException("The backup was made by a newer version of Avysen.");
        }

        if (manifest.Format < 1 || manifest.ParsedKind is null || manifest.Records is null || manifest.Files is null)
        {
            throw new InvalidDataException("The backup's manifest can't be read.");
        }

        return manifest;
    }

    /// <summary>Hashes an entry as it is read, never reading more than the manifest says it holds.</summary>
    private static async Task CheckEntryAsync(ZipArchiveEntry entry, BackupFile described, string? destination, CancellationToken cancellationToken)
    {
        if (entry.Length != described.Size)
        {
            throw new InvalidDataException("A file in the backup isn't the size its manifest says.");
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        if (destination is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        }

        await using var output = destination is null
            ? null
            : new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await using var input = await entry.OpenAsync(cancellationToken);

        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total += read;
            if (total > described.Size)
            {
                throw new InvalidDataException("A file in the backup isn't the size its manifest says.");
            }

            hash.AppendData(buffer, 0, read);
            if (output is not null)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }

        if (total != described.Size || !string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), described.Sha256, StringComparison.Ordinal))
        {
            throw new InvalidDataException("A file in the backup doesn't match its checksum.");
        }

        if (output is not null)
        {
            await output.FlushAsync(cancellationToken);
            output.Flush(flushToDisk: true);
        }
    }

    /// <summary>A relative path of plain names, such as <c>avysen.db</c> or <c>attachments/ab12.png</c>.</summary>
    /// <summary>
    /// Whether a file's bytes are already compressed, as JPEG, PNG, GIF, WebP, PDF, zip (and the office formats built
    /// on it), gzip, 7z and MP4 or QuickTime video are, so compressing them again would cost time and save nothing.
    /// Known by their first bytes, not by any name or type.
    /// </summary>
    public static bool IsCompressed(ReadOnlySpan<byte> header) =>
        header.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])
        || header.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])
        || header.StartsWith("GIF8"u8)
        || (header.StartsWith("RIFF"u8) && header.Length >= 12 && header[8..12].SequenceEqual("WEBP"u8))
        || header.StartsWith("%PDF"u8)
        || header.StartsWith((ReadOnlySpan<byte>)[0x50, 0x4B, 0x03, 0x04])
        || header.StartsWith((ReadOnlySpan<byte>)[0x1F, 0x8B])
        || header.StartsWith((ReadOnlySpan<byte>)[0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C])
        || (header.Length >= 8 && header[4..8].SequenceEqual("ftyp"u8));

    private static async Task<bool> IsCompressedAsync(string path, CancellationToken cancellationToken)
    {
        var header = new byte[12];
        await using var file = File.OpenRead(path);
        var length = await file.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        return IsCompressed(header.AsSpan(0, length));
    }

    private static bool IsSafePath(string path) =>
        path.Length <= 260 && path.Split('/').All(segment => SafeSegment().IsMatch(segment) && segment is not "." and not "..");

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeSegment();
}
