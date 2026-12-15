using System.Text;
using Bunit;
using Microsoft.JSInterop;

namespace Avysen.UI.Tests.Pages;

/// <summary>The editor island as bUnit plays it: mounts, and hands back whatever document a test gives it.</summary>
internal sealed class TestEditor
{
    public const string Module = "./_content/Avysen.UI/editor/editor.js";

    private readonly BunitJSModuleInterop _handle;
    private readonly TaskCompletionSource _mounting = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TestEditor(BunitJSInterop interop)
    {
        var module = interop.SetupModule(Module);
        _handle = module.SetupModule(invocation => invocation.Identifier == "mount");
        _handle.Mode = JSRuntimeMode.Loose;
        Mounts = module;
        Contains("""{"type":"doc","content":[{"type":"paragraph"}]}""");
    }

    /// <summary>
    /// The runtime to give the page so the call that mounts the island is not answered until <see cref="FinishMounting"/>,
    /// as when its answer is still on its way to .NET while the island is already there to type in.
    /// </summary>
    public IJSRuntime HoldingMount(IJSRuntime runtime) => new HeldRuntime(runtime, _mounting.Task, holdImport: false);

    /// <summary>
    /// The runtime to give the page so the island's script is not loaded until <see cref="FinishMounting"/>, as when it is
    /// still on its way.
    /// </summary>
    public IJSRuntime HoldingImport(IJSRuntime runtime) => new HeldRuntime(runtime, _mounting.Task, holdImport: true);

    /// <summary>Answers the held call that mounts the island.</summary>
    public void FinishMounting() => _mounting.SetResult();

    public BunitJSModuleInterop Mounts { get; }

    /// <summary>What the editor hands back when asked for its document.</summary>
    public void Contains(string json) => Contains(Encoding.UTF8.GetBytes(json));

    public void Contains(byte[] json) => _handle.Setup<IJSStreamReference>("getContentBytes").SetResult(new TestStreamReference(json));

    /// <summary>Makes reading the document back fail, as when its stream never arrives.</summary>
    public void Fails() => _handle.Setup<IJSStreamReference>("getContentBytes").SetException(new TimeoutException("The stream didn't arrive."));

    /// <summary>The times the page put the cursor in the editor.</summary>
    public int Focuses => _handle.Invocations.Count(invocation => invocation.Identifier == "focus");

    /// <summary>The times the island was mounted, and taken down.</summary>
    public int Mounted => Mounts.Invocations["mount"].Count;

    public int Destroyed => _handle.Invocations["destroy"].Count;

    /// <summary>The times the page asked the editor for its document.</summary>
    public int Reads => _handle.Invocations["getContentBytes"].Count;

    private sealed class HeldRuntime(IJSRuntime inner, Task gate, bool holdImport) : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (holdImport && identifier == "import")
            {
                await gate;
            }

            var result = await inner.InvokeAsync<TValue>(identifier, cancellationToken, args);
            return result is IJSObjectReference module ? (TValue)(object)new HeldModule(module, holdImport ? Task.CompletedTask : gate) : result;
        }
    }

    private sealed class HeldModule(IJSObjectReference inner, Task gate) : IJSObjectReference
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier == "mount")
            {
                await gate;
            }

            return await inner.InvokeAsync<TValue>(identifier, cancellationToken, args);
        }

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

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
