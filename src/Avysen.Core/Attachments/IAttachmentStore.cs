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
}

/// <summary>Bytes written to the attachments folder: their SHA-256, size, and first bytes.</summary>
public sealed record StoredFile(string Hash, long Size, byte[] Header);

/// <summary>A file larger than an attachment may be.</summary>
public sealed class AttachmentTooLargeException() : Exception($"An attachment can be at most {AttachmentService.MaxSizeText}.");
