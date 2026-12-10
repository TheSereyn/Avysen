using Avysen.Core.Captures;
using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>Processing a capture into a page from the Inbox (#153), in a real browser.</summary>
public class CaptureIntoPageTests
{
    [Test]
    public async Task A_capture_becomes_a_page_that_shows_its_text_and_where_it_came_from()
    {
        await using var host = await BrowserHost.StartAsync();
        var captures = host.Services.GetRequiredService<CaptureService>();
        await captures.CaptureAsync("Fence repair\nPosts are rotten at the base.\nAsk for three quotes.", "https://example.com/fencing");
        await host.OpenAsync("/inbox");

        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Make a page from Fence repair" }).ClickAsync();
        var form = host.Page.GetByRole(AriaRole.Group, new() { Name = "Make a page from Fence repair" });
        await Assertions.Expect(form.GetByLabel("Title")).ToHaveValueAsync("Fence repair");
        await Assertions.Expect(form.GetByLabel("Title")).ToBeFocusedAsync();
        await form.GetByRole(AriaRole.Button, new() { Name = "Create page" }).ClickAsync();

        await Assertions.Expect(host.Page.GetByText("Nothing to process.")).ToBeVisibleAsync();
        await host.Page.GetByRole(AriaRole.Status).GetByRole(AriaRole.Button, new() { Name = "Open" }).ClickAsync();

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Heading, new() { Name = "Fence repair", Level = 1 })).ToBeVisibleAsync();
        var editor = host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" });
        await Assertions.Expect(editor.Locator("p")).ToHaveTextAsync(["Posts are rotten at the base.", "Ask for three quotes.", "https://example.com/fencing"]);
        await Assertions.Expect(editor.Locator("a[href='https://example.com/fencing']")).ToBeVisibleAsync();
        var origin = host.Page.GetByRole(AriaRole.Region, new() { Name = "Origin" });
        await Assertions.Expect(origin).ToContainTextAsync("Ask for three quotes.");

        var page = (await host.Services.GetRequiredService<PageService>().GetTreeAsync()).Single().Page;
        await Assert.That(host.Page.Url).EndsWith($"/pages/{page.Id}");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }
}
