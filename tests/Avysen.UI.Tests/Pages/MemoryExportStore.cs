using System.Text;
using Avysen.Core.Export;

namespace Avysen.UI.Tests.Pages;

/// <summary>Exports in memory, for component tests; the data tests use real folders.</summary>
internal sealed class MemoryExportStore : IExportStore
{
    private readonly Dictionary<string, byte[]> _files = [];

    /// <summary>Set to make the next write fail, as a folder that can't be written to would.</summary>
    public Exception? FailNextWrite { get; set; }

    public IReadOnlyDictionary<string, byte[]> Files => _files;

    public string DefaultFolder => "/data/exports";

    public bool Exists(string path) => _files.Keys.Any(file =>
        file == path || file.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.Ordinal) || file.StartsWith(path + '/', StringComparison.Ordinal));

    public Task WriteTextAsync(string path, string text, CancellationToken cancellationToken = default) =>
        WriteAsync(path, Encoding.UTF8.GetBytes(text));

    public async Task CopyAsync(Stream content, string path, CancellationToken cancellationToken = default)
    {
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        await WriteAsync(path, copy.ToArray());
    }

    private Task WriteAsync(string path, byte[] bytes)
    {
        if (FailNextWrite is { } failure)
        {
            FailNextWrite = null;
            throw failure;
        }

        return _files.TryAdd(path, bytes) ? Task.CompletedTask : throw new IOException("The file is already there.");
    }
}
