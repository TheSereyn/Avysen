namespace Avysen.Core.Attachments;

/// <summary>Adds files to pages and finds them again.</summary>
public sealed class AttachmentService(IAttachmentStore store)
{
    /// <summary>The largest file that can be attached: 100 MB.</summary>
    public const long MaxSize = 100L * 1024 * 1024;

    /// <summary><see cref="MaxSize"/> as people read it.</summary>
    public const string MaxSizeText = "100 MB";

    /// <summary>
    /// Stores a file and records it. The bytes are written and checked before this returns, so a page saved
    /// afterwards never refers to a file that isn't there.
    /// </summary>
    /// <param name="content">The file's bytes.</param>
    /// <param name="name">The file's name as it came; any folder is dropped.</param>
    /// <param name="claimedType">The type it came with, which is only used when it isn't an image.</param>
    /// <param name="size">The size it was said to be, checked before anything is read.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="AttachmentTooLargeException">The file is over <see cref="MaxSize"/>.</exception>
    public async Task<Attachment> AddAsync(Stream content, string? name, string? claimedType, long size, CancellationToken cancellationToken = default)
    {
        if (size > MaxSize)
        {
            throw new AttachmentTooLargeException();
        }

        var stored = await store.WriteAsync(content, MaxSize, cancellationToken);
        var attachment = new Attachment
        {
            Hash = stored.Hash,
            Name = CleanName(name),
            ContentType = AttachmentTypes.Choose(stored.Header, claimedType),
            Size = stored.Size,
        };
        await store.AddAsync(attachment, cancellationToken);
        return attachment;
    }

    /// <summary>The attachment with this ID, unless it was never recorded.</summary>
    public Task<Attachment?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        store.FindAsync(id, cancellationToken);

    /// <summary>Opens an attachment's bytes to read, or returns null when its file is missing.</summary>
    public Stream? OpenRead(Attachment attachment) => store.OpenRead(attachment.Hash);

    /// <summary>
    /// A name safe to show and to offer when saving: the last part of any path, without control characters,
    /// trimmed and at most <see cref="Attachment.NameMaxLength"/> characters. An empty name becomes "Attachment".
    /// </summary>
    public static string CleanName(string? name)
    {
        var last = (name ?? "").Split('/', '\\')[^1];
        var clean = new string([.. last.Where(character => !char.IsControl(character))]).Trim();
        if (clean.Length > Attachment.NameMaxLength)
        {
            // Keep the extension, which says what the file is.
            var extension = Path.GetExtension(clean);
            extension = extension.Length is > 0 and <= 16 ? extension : "";
            clean = clean[..(Attachment.NameMaxLength - extension.Length)].TrimEnd() + extension;
        }

        return clean is "" or "." or ".." ? "Attachment" : clean;
    }
}
