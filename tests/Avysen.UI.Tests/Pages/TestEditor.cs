using System.Text;
using Bunit;
using Microsoft.JSInterop;

namespace Avysen.UI.Tests.Pages;

/// <summary>The editor island as bUnit plays it: mounts, and hands back whatever document a test gives it.</summary>
internal sealed class TestEditor
{
    public const string Module = "./_content/Avysen.UI/editor/editor.js";

    private readonly BunitJSModuleInterop _handle;

    public TestEditor(BunitJSInterop interop)
    {
        var module = interop.SetupModule(Module);
        _handle = module.SetupModule(invocation => invocation.Identifier == "mount");
        _handle.Mode = JSRuntimeMode.Loose;
        Mounts = module;
        Contains("""{"type":"doc","content":[{"type":"paragraph"}]}""");
    }

    public BunitJSModuleInterop Mounts { get; }

    /// <summary>What the editor hands back when asked for its document.</summary>
    public void Contains(string json) => Contains(Encoding.UTF8.GetBytes(json));

    public void Contains(byte[] json) => _handle.Setup<IJSStreamReference>("getContentBytes").SetResult(new TestStreamReference(json));

    /// <summary>The times the page asked the editor for its document.</summary>
    public int Reads => _handle.Invocations["getContentBytes"].Count;

    private sealed class TestStreamReference(byte[] bytes) : IJSStreamReference
    {
        public long Length => bytes.Length;

        public ValueTask<Stream> OpenReadStreamAsync(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) =>
            bytes.Length > maxAllowedSize
                ? throw new ArgumentOutOfRangeException(nameof(maxAllowedSize))
                : ValueTask.FromResult<Stream>(new MemoryStream(bytes));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
