namespace Avysen.Core.Attachments;

/// <summary>Where attachments' bytes and records are kept.</summary>
public interface IAttachmentStore
{
    /// <summary>
    /// Writes <paramref name="content"/> into the attachments folder under its SHA-256, reads it back to check
    /// it, and returns what was stored. A file already there with the same bytes is kept, not written again.
    /// </summary>
    /// <exception cref="AttachmentTooLargeException">The content is longer than <paramref name="maxBytes"/>; nothing is kept.</exception>
    Task<StoredFile> WriteAsync(Stream content, long maxBytes, CancellationToken cancellationToken = default);

    Task AddAsync(Attachment attachment, CancellationToken cancellationToken = default);

    Task<Attachment?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Opens a stored file to read, or returns null when it isn't there.</summary>
    Stream? OpenRead(string hash);

    /// <summary>Every attachment record.</summary>
    Task<IReadOnlyList<Attachment>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>The attachments some page's content refers to, whether or not the page is in the trash.</summary>
    Task<IReadOnlySet<Guid>> ListUsedAsync(CancellationToken cancellationToken = default);

    /// <summary>The files in the attachments folder, and those still being written, with when each was last written.</summary>
    IReadOnlyList<AttachmentFile> ListFiles();

    /// <summary>
    /// Removes attachment records in one transaction, except any a page has come to refer to meanwhile. Gives how many
    /// were removed.
    /// </summary>
    Task<int> RemoveUnusedAsync(IReadOnlyCollection<Attachment> attachments, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes files, each only if it is still last written before <paramref name="writtenBefore"/>, so one written
    /// again meanwhile, by an upload of the same bytes, is kept. Gives how many were removed.
    /// </summary>
    int RemoveFiles(IReadOnlyCollection<AttachmentFile> files, DateTimeOffset writtenBefore);
}

/// <summary>A file in the attachments folder: its name, whether it is still being written, and when it was last written.</summary>
public sealed record AttachmentFile(string Name, bool Incoming, DateTimeOffset WrittenAt);

/// <summary>Bytes written to the attachments folder: their SHA-256, size, and first bytes.</summary>
public sealed record StoredFile(string Hash, long Size, byte[] Header);

/// <summary>A file larger than an attachment may be.</summary>
public sealed class AttachmentTooLargeException() : Exception($"An attachment can be at most {AttachmentService.MaxSizeText}.");
