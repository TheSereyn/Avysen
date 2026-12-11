namespace Avysen.Core.Export;

/// <summary>Where exports are written: a folder the user chose, or <see cref="DefaultFolder"/>.</summary>
public interface IExportStore
{
    /// <summary>The folder exports go in when no other is chosen, as without the desktop app: <c>exports/</c> in the data directory.</summary>
    string DefaultFolder { get; }

    /// <summary>Whether a file or folder is at this path.</summary>
    bool Exists(string path);

    /// <summary>Writes text as UTF-8 to a new file, making its folder if need be. It never replaces a file.</summary>
    /// <exception cref="IOException">The file is already there, or it can't be written.</exception>
    Task WriteTextAsync(string path, string text, CancellationToken cancellationToken = default);

    /// <summary>Copies bytes to a new file, making its folder if need be. It never replaces a file.</summary>
    /// <exception cref="IOException">The file is already there, or it can't be written.</exception>
    Task CopyAsync(Stream content, string path, CancellationToken cancellationToken = default);
}
