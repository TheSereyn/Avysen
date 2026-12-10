using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>Writing blocks in a document (#143) in a real browser: Markdown shortcuts and the slash menu, by keyboard alone.</summary>
public class DocumentBlockTests
{
    [Test]
    public async Task Markdown_shortcuts_make_every_block_and_mark()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Shortcuts");
        await OpenAsync(host, page);
        var keyboard = host.Page.Keyboard;

        await Editor(host).ClickAsync();
        await keyboard.TypeAsync("# Heading one");
        await keyboard.PressAsync("Enter");
        await keyboard.TypeAsync("## Heading two");
        await keyboard.PressAsync("Enter");
        await keyboard.TypeAsync("### Heading three");
        await keyboard.PressAsync("Enter");
        await keyboard.TypeAsync("- A bullet");
        await PressTwiceAsync(keyboard, "Enter");
        await keyboard.TypeAsync("1. A number");
        await PressTwiceAsync(keyboard, "Enter");
        await keyboard.TypeAsync("[ ] A thing to do");
        await PressTwiceAsync(keyboard, "Enter");
        await keyboard.TypeAsync("> A quote");
        await PressTwiceAsync(keyboard, "Enter");
        await keyboard.TypeAsync("---");
        await keyboard.TypeAsync("Some **bold** and *leaning* and ~~struck~~ and `code` and [a link](https://example.com) ");
        await keyboard.PressAsync("Enter");
        await keyboard.TypeAsync("``` ");
        await keyboard.TypeAsync("let seeds = 12;");

        // The page title is the only h1, so the document's headings are drawn a level down.
        var document = Editor(host);
        await Assertions.Expect(document.Locator("h2")).ToHaveTextAsync("Heading one");
        await Assertions.Expect(document.Locator("h3")).ToHaveTextAsync("Heading two");
        await Assertions.Expect(document.Locator("h4")).ToHaveTextAsync("Heading three");
        await Assertions.Expect(document.Locator("ul:not([data-type]) > li")).ToHaveTextAsync("A bullet");
        await Assertions.Expect(document.Locator("ol > li")).ToHaveTextAsync("A number");
        await Assertions.Expect(document.Locator("ul[data-type=taskList] > li > div")).ToHaveTextAsync("A thing to do");
        await Assertions.Expect(document.GetByRole(AriaRole.Checkbox, new() { Name = "Checklist item: A thing to do" })).ToBeVisibleAsync();
        await Assertions.Expect(document.Locator("blockquote")).ToHaveTextAsync("A quote");
        await Assertions.Expect(document.Locator("hr")).ToHaveCountAsync(1);
        await Assertions.Expect(document.Locator("strong")).ToHaveTextAsync("bold");
        await Assertions.Expect(document.Locator("em")).ToHaveTextAsync("leaning");
        await Assertions.Expect(document.Locator("s")).ToHaveTextAsync("struck");
        await Assertions.Expect(document.Locator("p code")).ToHaveTextAsync("code");
        await Assertions.Expect(document.Locator("a[href='https://example.com']")).ToHaveTextAsync("a link");
        await Assertions.Expect(document.Locator("pre code")).ToHaveTextAsync("let seeds = 12;");

        // What the shortcuts made is a document the host accepts.
        await document.BlurAsync();
        var content = await SavedAsync(pages, page, json => json.Contains("let seeds", StringComparison.Ordinal));
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Saved");
        foreach (var type in new[] { "heading", "bulletList", "orderedList", "taskList", "blockquote", "horizontalRule", "codeBlock", "bold", "italic", "strike", "code", "link" })
        {
            await Assert.That(content.Json).Contains($"\"type\":\"{type}\"");
        }

        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task The_slash_menu_lists_every_block_filters_as_you_type_and_inserts_by_keyboard()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Slash");
        await OpenAsync(host, page);
        var keyboard = host.Page.Keyboard;

        await Editor(host).ClickAsync();
        await keyboard.TypeAsync("/");

        var menu = Menu(host);
        await Assertions.Expect(menu).ToBeVisibleAsync();
        await Assertions.Expect(menu.GetByRole(AriaRole.Option)).ToHaveTextAsync(
            ["Text", "Heading 1", "Heading 2", "Heading 3", "Bulleted list", "Numbered list", "Checklist", "Quote", "Code block", "Callout", "Create task here", "Task list", "Image or file", "Table", "Divider"]);
        await Assertions.Expect(menu.GetByRole(AriaRole.Option, new() { Name = "Text" })).ToHaveAttributeAsync("aria-selected", "true");

        // The text keeps focus, and says which option is chosen.
        await Assertions.Expect(Editor(host)).ToBeFocusedAsync();
        await keyboard.PressAsync("ArrowDown");
        await keyboard.PressAsync("ArrowDown");
        var chosen = menu.GetByRole(AriaRole.Option, new() { Name = "Heading 2" });
        await Assertions.Expect(chosen).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(Editor(host)).ToHaveAttributeAsync("aria-activedescendant", (await chosen.GetAttributeAsync("id"))!);

        await keyboard.TypeAsync("call");
        await Assertions.Expect(menu.GetByRole(AriaRole.Option)).ToHaveTextAsync(["Callout"]);
        await keyboard.PressAsync("Enter");

        await Assertions.Expect(menu).ToBeHiddenAsync();
        await keyboard.TypeAsync("Water the beans on Sundays");
        await Assertions.Expect(Editor(host).Locator("aside.callout")).ToHaveTextAsync("Water the beans on Sundays");
        await Assertions.Expect(Editor(host)).Not.ToContainTextAsync("/call");

        await Editor(host).BlurAsync();
        var content = await SavedAsync(pages, page, json => json.Contains("callout", StringComparison.Ordinal));
        await Assert.That(content.Json).Contains("\"type\":\"callout\"");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task The_slash_menu_says_when_nothing_matches_and_Escape_leaves_the_text_as_typed()
    {
        await using var host = await BrowserHost.StartAsync();
        var page = await host.Services.GetRequiredService<PageService>().CreateAsync("Slash");
        await OpenAsync(host, page);
        var keyboard = host.Page.Keyboard;

        await Editor(host).ClickAsync();
        await keyboard.TypeAsync("Half /zz");
        await Assertions.Expect(Menu(host)).ToContainTextAsync("No blocks match");

        await keyboard.PressAsync("Escape");

        await Assertions.Expect(Menu(host)).ToBeHiddenAsync();
        await Assert.That(await Editor(host).GetAttributeAsync("aria-activedescendant")).IsNull();
        await Assertions.Expect(Editor(host).Locator("p")).ToHaveTextAsync("Half /zz");
    }

    private static async Task PressTwiceAsync(IKeyboard keyboard, string key)
    {
        await keyboard.PressAsync(key);
        await keyboard.PressAsync(key);
    }

    private static async Task OpenAsync(BrowserHost host, LibraryPage page)
    {
        await host.OpenAsync($"/pages/{page.Id}");
        await host.Page.Locator(".ProseMirror").WaitForAsync();
    }

    /// <summary>Waits for the page's stored content to satisfy a condition, as the save is made after the browser's event.</summary>
    private static async Task<PageContent> SavedAsync(PageService pages, LibraryPage page, Func<string, bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var content = await pages.GetContentAsync(page);
            if (condition(content.Json) || DateTime.UtcNow > deadline)
            {
                return content;
            }

            await Task.Delay(50);
        }
    }

    private static ILocator Editor(BrowserHost host) => host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" });

    private static ILocator Menu(BrowserHost host) => host.Page.GetByRole(AriaRole.Listbox, new() { Name = "Insert a block" });

    private static ILocator Status(BrowserHost host) => host.Page.Locator(".save-status");
}
