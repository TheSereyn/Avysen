using Avysen.Core.Records;

namespace Avysen.Core.Attachments;

/// <summary>
/// A file added to a page. The bytes are in the attachments folder under their SHA-256, so a file added
/// twice is stored once; each addition is its own record, with the name and type it came with.
/// </summary>
public sealed class Attachment : Record
{
    /// <summary>The longest name kept.</summary>
    public const int NameMaxLength = 255;

    /// <summary>The longest type kept.</summary>
    public const int ContentTypeMaxLength = 127;

    /// <summary>The SHA-256 of the bytes, as 64 lowercase hexadecimal digits: the file's name in the folder.</summary>
    public string Hash { get; set; } = "";

    /// <summary>The file's name as it was added, without any folder.</summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// The type Avysen gave the file: an image type only when the bytes are that image, otherwise the type it
    /// came with, if well formed, or <c>application/octet-stream</c>.
    /// </summary>
    public string ContentType { get; set; } = AttachmentTypes.Unknown;

    /// <summary>The size in bytes.</summary>
    public long Size { get; set; }

    /// <summary>Whether the page shows it as an image, rather than offering it as a download.</summary>
    public bool IsImage => AttachmentTypes.IsImage(ContentType);
}
