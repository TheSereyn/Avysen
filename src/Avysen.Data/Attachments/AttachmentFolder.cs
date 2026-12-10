namespace Avysen.Data.Attachments;

/// <summary>
/// The attachments folder in the data directory. Each file is named by the SHA-256 of its bytes, as 64
/// lowercase hexadecimal digits. Files being written are in <see cref="IncomingPath"/> until they are checked.
/// </summary>
public sealed record AttachmentFolder(string Path)
{
    public const string FolderName = "attachments";

    public static AttachmentFolder InDirectory(string dataDirectory) =>
        new(System.IO.Path.Combine(dataDirectory, FolderName));

    /// <summary>Where a file is written before it is checked and moved into place.</summary>
    public string IncomingPath => System.IO.Path.Combine(Path, "incoming");

    /// <summary>The path of the file with this SHA-256.</summary>
    public string PathOf(string hash) =>
        IsHash(hash) ? System.IO.Path.Combine(Path, hash) : throw new ArgumentException("Not a SHA-256 in lowercase hexadecimal.", nameof(hash));

    /// <summary>Whether a name is a SHA-256 in lowercase hexadecimal, as attachments are named.</summary>
    public static bool IsHash(string name) =>
        name.Length == 64 && name.All(character => char.IsAsciiDigit(character) || character is >= 'a' and <= 'f');
}
