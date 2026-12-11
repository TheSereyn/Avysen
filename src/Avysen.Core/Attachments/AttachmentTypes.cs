using System.Text.RegularExpressions;

namespace Avysen.Core.Attachments;

/// <summary>
/// Chooses an attachment's type. The type a file comes with is only a claim, so an image type is given only
/// when the bytes start as that image does. Only PNG, JPEG, GIF and WebP show in a page; everything else,
/// SVG included, is only ever downloaded.
/// </summary>
public static partial class AttachmentTypes
{
    /// <summary>The type of a file Avysen doesn't know.</summary>
    public const string Unknown = "application/octet-stream";

    /// <summary>How many of a file's first bytes <see cref="Choose"/> needs to see.</summary>
    public const int HeaderLength = 12;

    private static readonly (string Type, byte?[] Signature)[] _images =
    [
        ("image/png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
        ("image/jpeg", [0xFF, 0xD8, 0xFF]),
        ("image/gif", [0x47, 0x49, 0x46, 0x38]),
        // RIFF, then the size, then WEBP.
        ("image/webp", [0x52, 0x49, 0x46, 0x46, null, null, null, null, 0x57, 0x45, 0x42, 0x50]),
    ];

    /// <summary>Whether a type is one a page shows as an image.</summary>
    public static bool IsImage(string contentType) => _images.Any(image => image.Type == contentType);

    /// <summary>
    /// The type to record for a file whose bytes start with <paramref name="header"/> and that came with
    /// <paramref name="claimedType"/>.
    /// </summary>
    public static string Choose(ReadOnlySpan<byte> header, string? claimedType)
    {
        foreach (var (type, signature) in _images)
        {
            if (Starts(header, signature))
            {
                return type;
            }
        }

        var claimed = claimedType?.Trim().ToLowerInvariant() ?? "";
        return claimed.Length <= Attachment.ContentTypeMaxLength && MediaType().IsMatch(claimed) && !IsImage(claimed)
            ? claimed
            : Unknown;
    }

    private static bool Starts(ReadOnlySpan<byte> header, byte?[] signature)
    {
        if (header.Length < signature.Length)
        {
            return false;
        }

        for (var i = 0; i < signature.Length; i++)
        {
            if (signature[i] is { } expected && header[i] != expected)
            {
                return false;
            }
        }

        return true;
    }

    // A type and subtype of token characters (RFC 9110), with no parameters.
    [GeneratedRegex("^[a-z0-9][a-z0-9!#$&^_.+-]*/[a-z0-9][a-z0-9!#$&^_.+-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex MediaType();
}
