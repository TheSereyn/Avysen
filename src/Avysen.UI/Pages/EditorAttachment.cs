using Avysen.Core.Attachments;

namespace Avysen.UI.Pages;

/// <summary>A stored attachment as the editor island inserts it: an image, or a file to download under its name.</summary>
public sealed record EditorAttachment(string Id, bool Image, string Name)
{
    public static EditorAttachment From(Attachment attachment) => new(attachment.Id.ToString("D"), attachment.IsImage, attachment.Name);
}
