using System.Text.Json;
using Avysen.Core.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>
/// The editor spike (#140): a Blazor component mounted as a live embed inside the Tiptap editor, through
/// undo, paste and re-rendering, within the Content Security Policy.
/// </summary>
public class EditorEmbedTests
{
    /// <summary>Tests that copy and paste take turns, since every page in the browser shares its clipboard.</summary>
    private const string Clipboard = "clipboard";

    [Test]
    public async Task Mounts_a_component_into_an_embed_that_reads_the_task()
    {
        await using var host = await OpenAsync();

        await Assertions.Expect(Embeds(host)).ToHaveCountAsync(1);
        await Assertions.Expect(Embeds(host)).ToContainTextAsync("Water the plants");
        await Assertions.Expect(Mounted(host)).ToHaveTextAsync("1");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Updates_when_the_task_changes_elsewhere()
    {
        await using var host = await OpenAsync();

        await host.Page.ClickAsync("#complete");

        await Assertions.Expect(Embeds(host)).ToHaveAttributeAsync("data-status", "Done");
    }

    [Test]
    [NotInParallel(Clipboard)]
    public async Task Two_embeds_of_one_task_both_update_when_one_is_ticked()
    {
        await using var host = await OpenAsync();
        await SelectEmbedAsync(host);
        await host.Page.Keyboard.PressAsync("Control+c");
        await CaretAfterAsync(host, "After the embed");
        await host.Page.Keyboard.PressAsync("Control+v");
        await Assertions.Expect(Embeds(host)).ToHaveCountAsync(2);

        await Embeds(host).First.GetByRole(AriaRole.Checkbox).ClickAsync();

        await Assertions.Expect(Embeds(host).Nth(0)).ToHaveAttributeAsync("data-status", "Done");
        await Assertions.Expect(Embeds(host).Nth(1)).ToHaveAttributeAsync("data-status", "Done");
        await Assertions.Expect(Mounted(host)).ToHaveTextAsync("2");
    }

    [Test]
    public async Task Deleting_undoing_and_redoing_mount_and_dispose_the_component()
    {
        await using var host = await OpenAsync();

        await SelectEmbedAsync(host);
        await host.Page.Keyboard.PressAsync("Delete");
        await Assertions.Expect(Embeds(host)).ToHaveCountAsync(0);
        await Assertions.Expect(Mounted(host)).ToHaveTextAsync("0");

        await host.Page.Keyboard.PressAsync("Control+z");
        await Assertions.Expect(Embeds(host)).ToHaveCountAsync(1);
        await Assertions.Expect(Mounted(host)).ToHaveTextAsync("1");

        await host.Page.Keyboard.PressAsync("Control+Shift+z");
        await Assertions.Expect(Embeds(host)).ToHaveCountAsync(0);
        await Assertions.Expect(Mounted(host)).ToHaveTextAsync("0");

        // Removing an embed leaves its task alone.
        await Assert.That(await host.Services.GetRequiredService<TaskService>().FindAsync(host.TaskId)).IsNotNull();
    }

    [Test]
    [NotInParallel(Clipboard)]
    public async Task Cutting_and_pasting_moves_the_embed_with_one_component()
    {
        await using var host = await OpenAsync();

        await SelectEmbedAsync(host);
        await host.Page.Keyboard.PressAsync("Control+x");
        await Assertions.Expect(Mounted(host)).ToHaveTextAsync("0");
        await CaretAfterAsync(host, "After the embed");
        await host.Page.Keyboard.PressAsync("Control+v");

        await Assertions.Expect(Embeds(host)).ToHaveCountAsync(1);
        await Assertions.Expect(Mounted(host)).ToHaveTextAsync("1");
        var blocks = await BlocksAsync(host);
        await Assert.That(blocks.IndexOf("taskRef")).IsGreaterThan(blocks.IndexOf("After the embed"));
    }

    [Test]
    public async Task Dragging_moves_the_embed_with_one_component()
    {
        await using var host = await OpenAsync();

        await host.Page.Locator(".embed").DragToAsync(host.Page.Locator(".ProseMirror").GetByText("After the embed"), new() { SourcePosition = _frame, TargetPosition = new() { X = 200, Y = 18 } });

        await Assertions.Expect(Embeds(host)).ToHaveCountAsync(1);
        await Assertions.Expect(Mounted(host)).ToHaveTextAsync("1");
        var blocks = await BlocksAsync(host);
        await Assert.That(blocks.IndexOf("taskRef")).IsGreaterThan(blocks.IndexOf("After the embed"));
    }

    [Test]
    public async Task Removing_the_editor_disposes_its_embeds()
    {
        await using var host = await OpenAsync();

        await host.Page.ClickAsync("#remove-editor");

        await Assertions.Expect(Mounted(host)).ToHaveTextAsync("0");
    }

    [Test]
    public async Task The_keyboard_moves_into_the_embed_and_back_to_the_text()
    {
        await using var host = await OpenAsync();

        await SelectEmbedAsync(host);
        await host.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(Embeds(host).GetByRole(AriaRole.Checkbox)).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(Embeds(host).GetByRole(AriaRole.Button, new() { Name = "Open" })).ToBeFocusedAsync();

        await host.Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Test document" })).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("ArrowDown");
        await host.Page.Keyboard.TypeAsync("Typed ");

        await Assert.That(await BlocksAsync(host)).IsEquivalentTo(["Before the embed", "taskRef", "Typed After the embed"]);
        // Enter on the embed didn't change the document, and the task wasn't touched.
        await Assertions.Expect(Embeds(host)).ToHaveAttributeAsync("data-status", "ToDo");
    }

    [Test]
    public async Task Typing_and_selecting_around_the_embed_work_as_in_text()
    {
        await using var host = await OpenAsync();

        await CaretAfterAsync(host, "Before the embed");
        await host.Page.Keyboard.TypeAsync(", typed");
        await host.Page.Keyboard.PressAsync("Enter");
        await host.Page.Keyboard.TypeAsync("New line");
        await Assert.That(await BlocksAsync(host)).IsEquivalentTo(["Before the embed, typed", "New line", "taskRef", "After the embed"]);

        // A selection from the text above to the text below takes the embed with it, and undo brings it back.
        // Edits closer together than half a second are one step to undo, so this one waits to be its own.
        await Task.Delay(TimeSpan.FromMilliseconds(600));
        await CaretAfterAsync(host, "New line");
        await host.Page.Keyboard.PressAsync("Shift+ArrowDown");
        await host.Page.Keyboard.PressAsync("Shift+End");
        await host.Page.Keyboard.PressAsync("Backspace");
        await Assertions.Expect(Mounted(host)).ToHaveTextAsync("0");
        await Assert.That(string.Join(" | ", await BlocksAsync(host))).IsEqualTo("Before the embed, typed | New line");
        await CaretAfterAsync(host, "New line");
        await host.Page.Keyboard.PressAsync("Control+z");
        await Assertions.Expect(Mounted(host)).ToHaveTextAsync("1");
        await Assert.That(string.Join(" | ", await BlocksAsync(host))).IsEqualTo("Before the embed, typed | New line | taskRef | After the embed");
    }

    [Test]
    public async Task Composes_text_with_an_input_method_beside_the_embed()
    {
        await using var host = await OpenAsync();
        await CaretAfterAsync(host, "After the embed");
        await host.Page.Keyboard.TypeAsync(" ");

        // As an input method does: a composition shown while typing, then committed.
        var session = await host.Page.Context.NewCDPSessionAsync(host.Page);
        await session.SendAsync("Input.imeSetComposition", new Dictionary<string, object> { ["text"] = "にほ", ["selectionStart"] = 2, ["selectionEnd"] = 2 });
        await session.SendAsync("Input.imeSetComposition", new Dictionary<string, object> { ["text"] = "にほん", ["selectionStart"] = 3, ["selectionEnd"] = 3 });
        await session.SendAsync("Input.insertText", new Dictionary<string, object> { ["text"] = "日本" });

        await Assert.That(await BlocksAsync(host)).IsEquivalentTo(["Before the embed", "taskRef", "After the embed 日本"]);
        await Assertions.Expect(Mounted(host)).ToHaveTextAsync("1");
    }

    [Test]
    [NotInParallel(Clipboard)]
    public async Task Every_block_the_slice_plans_stays_within_the_content_security_policy()
    {
        await using var host = await OpenAsync();

        await host.Page.ClickAsync("#every-block");
        await Assertions.Expect(host.Page.Locator(".ProseMirror table")).ToHaveCountAsync(1);
        await Assertions.Expect(Mounted(host)).ToHaveTextAsync("1");
        // Typing in a table, and Tab from its last cell, which adds a row.
        await host.Page.Locator(".ProseMirror td").Last.ClickAsync();
        await host.Page.Keyboard.PressAsync("End");
        await host.Page.Keyboard.PressAsync("Tab");
        await host.Page.Keyboard.TypeAsync("Two");
        await Assertions.Expect(host.Page.Locator(".ProseMirror table tr")).ToHaveCountAsync(3);
        // Copying serialises the selection to HTML, which is where style attributes would appear.
        await host.Page.Keyboard.PressAsync("Control+a");
        await host.Page.Keyboard.PressAsync("Control+c");
        // Dragging shows the drop cursor, which is placed by style. A drag that starts in the component,
        // with a selection around it, is refused: Chromium would drag the selection with inline styles.
        await host.Page.Locator(".embed").DragToAsync(host.Page.Locator(".ProseMirror").GetByText("Heading two"), new() { SourcePosition = _frame });
        await host.Page.Keyboard.PressAsync("Control+a");
        await host.Page.Locator(".embed-content").DragToAsync(host.Page.Locator(".ProseMirror").GetByText("Heading three"));
        await Assertions.Expect(host.Page.Locator(".ProseMirror table")).ToHaveCountAsync(1);

        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    private static async Task<BrowserHost> OpenAsync()
    {
        var host = await BrowserHost.StartAsync();
        await host.Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        var task = await host.Services.GetRequiredService<TaskService>().CreateAsync("Water the plants");
        host.TaskId = task.Id;
        await host.OpenAsync($"/test/editor-embed/{task.Id}");
        // The component mounts into the embed after the editor is ready; under load that can be a moment later,
        // and a key or a drag before it would find nothing there, or the page moving.
        await Assertions.Expect(Embeds(host).GetByRole(AriaRole.Checkbox)).ToBeVisibleAsync();
        return host;
    }

    /// <summary>A point on an embed's frame, outside the component, where a drag starts.</summary>
    private static readonly SourcePosition _frame = new() { X = 3, Y = 3 };

    private static ILocator Embeds(BrowserHost host) => host.Page.Locator(".embed .test-task");

    private static ILocator Mounted(BrowserHost host) => host.Page.Locator("#mounted");

    /// <summary>Puts the caret at the end of a paragraph, then selects the embed below it with the arrow key.</summary>
    private static async Task SelectEmbedAsync(BrowserHost host)
    {
        await CaretAfterAsync(host, "Before the embed");
        await host.Page.Keyboard.PressAsync("ArrowDown");
    }

    private static async Task CaretAfterAsync(BrowserHost host, string text)
    {
        await host.Page.Locator(".ProseMirror").GetByText(text).ClickAsync();
        await host.Page.Keyboard.PressAsync("End");
    }

    /// <summary>The document's top-level blocks: a paragraph's text, or the node's type.</summary>
    private static async Task<List<string>> BlocksAsync(BrowserHost host)
    {
        var reads = await host.Page.Locator("#document").GetAttributeAsync("data-reads");
        await host.Page.ClickAsync("#read");
        await Assertions.Expect(host.Page.Locator("#document")).Not.ToHaveAttributeAsync("data-reads", reads ?? "0");
        using var document = JsonDocument.Parse(await host.Page.Locator("#document").TextContentAsync() ?? "");
        var blocks = new List<string>();
        foreach (var block in document.RootElement.GetProperty("content").EnumerateArray())
        {
            var type = block.GetProperty("type").GetString()!;
            blocks.Add(type == "paragraph"
                ? string.Concat(block.TryGetProperty("content", out var content) ? content.EnumerateArray().Select(text => text.GetProperty("text").GetString()) : [])
                : type);
        }

        return blocks;
    }
}
