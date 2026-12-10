using System.Text;
using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>Saving a page's content (#141) in a real browser: when it saves, what it shows, and what never reaches the logs.</summary>
public class PageContentTests
{
    // Text a test types, which must never appear in the logs.
    private const string Secret = "Plant the purple beans by the north fence";

    [Test]
    public async Task Typing_saves_after_typing_stops_and_the_text_is_there_after_a_reload()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Garden");
        await OpenAsync(host, page);

        await Editor(host).ClickAsync();
        await host.Page.Keyboard.TypeAsync(Secret);

        await Assertions.Expect(Status(host)).ToHaveTextAsync("Saving…");
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Saved");
        await Assert.That((await pages.GetContentAsync(page)).Json).Contains(Secret);

        await OpenAsync(host, page);
        await Assertions.Expect(Editor(host)).ToContainTextAsync(Secret);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
        await Assert.That(host.Logs.Entries.Where(entry => entry.Contains("purple beans", StringComparison.Ordinal))).IsEmpty();
    }

    [Test]
    public async Task A_document_larger_than_one_message_saves()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Long notes");
        var paragraphs = string.Join(",", Enumerable.Range(1, 600).Select(i => $$"""{"type":"paragraph","content":[{"type":"text","text":"Line {{i}} of the long notes, long enough to add up."}]}"""));
        await pages.SaveContentAsync(await pages.GetContentAsync(page), Encoding.UTF8.GetBytes($$"""{"type":"doc","content":[{{paragraphs}}]}"""));
        await OpenAsync(host, page);

        await Editor(host).PressAsync("Control+End");
        await host.Page.Keyboard.TypeAsync(" The end.");
        await Editor(host).BlurAsync();

        // It was saved before typing too, so the status alone can't say this save has happened.
        var content = await SavedAsync(pages, page, json => json.Contains("The end.", StringComparison.Ordinal));
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Saved");
        await Assert.That(content.Json.Length).IsGreaterThan(32 * 1024);
    }

    [Test]
    public async Task A_save_that_meets_a_newer_version_is_shown_and_the_typed_text_stays()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Garden");
        await OpenAsync(host, page);
        await pages.SaveContentAsync(await pages.GetContentAsync(page), Encoding.UTF8.GetBytes(
            """{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"Saved in another window"}]}]}"""));

        await Editor(host).ClickAsync();
        await host.Page.Keyboard.TypeAsync(Secret);
        await Editor(host).BlurAsync();

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("changed somewhere else");
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Not saved");
        await Assertions.Expect(Editor(host)).ToContainTextAsync(Secret);
        await Assert.That((await pages.GetContentAsync(page)).Json).Contains("Saved in another window");

        await host.Page.GetByRole(AriaRole.Alert).GetByRole(AriaRole.Button, new() { Name = "Reload" }).ClickAsync();

        await Assertions.Expect(Editor(host)).ToContainTextAsync("Saved in another window");
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Saved");
        await Assert.That(host.Logs.Entries.Where(entry => entry.Contains("purple beans", StringComparison.Ordinal))).IsEmpty();
    }

    [Test]
    public async Task Pages_are_in_the_sidebar()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.OpenAsync("/today");

        await host.Page.GetByRole(AriaRole.Navigation, new() { Name = "Main" }).GetByRole(AriaRole.Link, new() { Name = "Pages" }).ClickAsync();

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Heading, new() { Name = "Pages", Level = 1 })).ToBeVisibleAsync();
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

    private static ILocator Status(BrowserHost host) => host.Page.Locator(".save-status");
}
