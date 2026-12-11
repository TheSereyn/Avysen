using System.Security.Cryptography;
using Avysen.Core.Attachments;

namespace Avysen.UI.Tests.Pages;

/// <summary>Attachments in memory, for component tests; the data tests use real files.</summary>
internal sealed class MemoryAttachmentStore : IAttachmentStore
{
    private readonly Dictionary<string, byte[]> _files = [];
    private readonly Dictionary<Guid, Attachment> _attachments = [];

    /// <summary>Set to make the next write fail, as a full disk would.</summary>
    public Exception? FailNextWrite { get; set; }

    public IReadOnlyCollection<Attachment> Attachments => _attachments.Values;

    public async Task<StoredFile> WriteAsync(Stream content, long maxBytes, CancellationToken cancellationToken = default)
    {
        if (FailNextWrite is { } failure)
        {
            FailNextWrite = null;
            throw failure;
        }

        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        if (copy.Length > maxBytes)
        {
            throw new AttachmentTooLargeException();
        }

        var bytes = copy.ToArray();
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        _files[hash] = bytes;
        return new StoredFile(hash, bytes.Length, bytes[..Math.Min(bytes.Length, AttachmentTypes.HeaderLength)]);
    }

    public Task AddAsync(Attachment attachment, CancellationToken cancellationToken = default)
    {
        attachment.Id = Guid.CreateVersion7();
        _attachments[attachment.Id] = attachment;
        return Task.CompletedTask;
    }

    public Task<Attachment?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_attachments.GetValueOrDefault(id));

    public Stream? OpenRead(string hash) => _files.TryGetValue(hash, out var bytes) ? new MemoryStream(bytes) : null;

    public Task<IReadOnlyList<Attachment>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Attachment>>([.. _attachments.Values]);

    public Task<IReadOnlySet<Guid>> ListUsedAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());

    public IReadOnlyList<AttachmentFile> ListFiles() => [];

    public Task<int> RemoveUnusedAsync(IReadOnlyCollection<Attachment> attachments, CancellationToken cancellationToken = default) =>
        Task.FromResult(0);

    public int RemoveFiles(IReadOnlyCollection<AttachmentFile> files, DateTimeOffset writtenBefore) => 0;
}
