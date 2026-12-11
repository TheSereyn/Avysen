using System.Text;
using Avysen.Core.Export;

namespace Avysen.Data.Export;

/// <summary>Writes exports to disk, never replacing a file that is already there.</summary>
public sealed class ExportStore(string dataDirectory) : IExportStore
{
    public const string FolderName = "exports";

    private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public string DefaultFolder { get; } = Path.Combine(dataDirectory, FolderName);

    public bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    public async Task WriteTextAsync(string path, string text, CancellationToken cancellationToken = default)
    {
        await using var file = Create(path);
        await file.WriteAsync(_utf8.GetBytes(text), cancellationToken);
    }

    public async Task CopyAsync(Stream content, string path, CancellationToken cancellationToken = default)
    {
        await using var file = Create(path);
        await content.CopyToAsync(file, cancellationToken);
    }

    private static FileStream Create(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 81920, useAsync: true);
    }
}
