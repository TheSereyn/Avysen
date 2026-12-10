using System.Text.Json;
using Avysen.UI.Pages;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace Avysen.UI.Tests.Pages;

public class DocumentEditorTests
{
    private const string Module = "./_content/Avysen.UI/editor/editor.js";

    [Test]
    public async Task Mounts_the_island_with_the_content_label_and_embeds_then_says_it_is_ready()
    {
        using var context = new BunitContext();
        var island = context.JSInterop.SetupModule(Module);
        island.SetupModule(invocation => invocation.Identifier == "mount");
        var content = JsonDocument.Parse("""{"type":"doc","content":[]}""").RootElement;
        var ready = false;

        context.Render<DocumentEditor>(parameters => parameters
            .Add(editor => editor.Label, "Meeting notes")
            .Add(editor => editor.Content, content)
            .Add(editor => editor.Embeds, new Dictionary<string, string> { ["taskRef"] = "task-embed" })
            .Add(editor => editor.OnReady, EventCallback.Factory.Create(this, () => ready = true)));

        var mount = island.Invocations["mount"].Single();
        var options = JsonSerializer.SerializeToElement(mount.Arguments[1]);
        await Assert.That(options.GetProperty("label").GetString()).IsEqualTo("Meeting notes");
        await Assert.That(options.GetProperty("embeds").GetProperty("taskRef").GetString()).IsEqualTo("task-embed");
        await Assert.That(options.GetProperty("content").GetProperty("type").GetString()).IsEqualTo("doc");
        await Assert.That(ready).IsTrue();
    }
}
