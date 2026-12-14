using System.Text.RegularExpressions;
using Avysen.Core.Areas;
using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>Internal links and backlinks (#149) in a real browser, by keyboard.</summary>
public class PageLinkTests
{
    [Test]
    public async Task Double_bracket_finds_a_page_by_title_links_it_and_the_target_lists_the_page_as_a_backlink()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var notes = await pages.CreateAsync("Notes");
        var garden = await pages.CreateAsync("Garden plan");
        await host.Services.GetRequiredService<AreaService>().CreateAsync("Gardening");
        await OpenAsync(host, notes);
        var keyboard = host.Page.Keyboard;

        await Editor(host).ClickAsync();
        await keyboard.TypeAsync("See [[garden p");

        var picker = host.Page.GetByRole(AriaRole.Listbox, new() { Name = "Link to a page or area" });
        await Assertions.Expect(picker.GetByRole(AriaRole.Option)).ToHaveTextAsync(["Garden plan Page"]);
        await keyboard.PressAsync("Enter");

        await Assertions.Expect(picker).ToBeHiddenAsync();
        await Assertions.Expect(Editor(host).Locator("a.record-link")).ToHaveTextAsync("Garden plan");
        await Assertions.Expect(Editor(host)).ToHaveTextAsync("See Garden plan ");
        await Editor(host).BlurAsync();
        await Assertions.Expect(host.Page.Locator(".save-status")).ToHaveTextAsync("Saved");
        await WaitForAsync(async () => (await pages.GetBacklinksAsync(garden)).Count == 1);

        await OpenAsync(host, garden);
        var backlinks = host.Page.GetByRole(AriaRole.List, new() { Name = "Linked from" });
        await Assertions.Expect(backlinks.GetByRole(AriaRole.Link)).ToHaveTextAsync(["Notes"]);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task At_finds_an_area_and_a_selected_link_opens_with_Enter()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var notes = await pages.CreateAsync("Notes");
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        await OpenAsync(host, notes);
        var keyboard = host.Page.Keyboard;

        await Editor(host).ClickAsync();
        await keyboard.TypeAsync("@hom");
        var picker = host.Page.GetByRole(AriaRole.Listbox, new() { Name = "Link to a page or area" });
        await Assertions.Expect(picker.GetByRole(AriaRole.Option)).ToHaveTextAsync(["Home Area"]);
        await keyboard.PressAsync("Enter");
        await Assertions.Expect(Editor(host).Locator("a.record-link")).ToHaveTextAsync("Home");

        // Back over the space, then onto the link, which selects it.
        await keyboard.PressAsync("ArrowLeft");
        await keyboard.PressAsync("ArrowLeft");
        await Assertions.Expect(Editor(host).Locator("a.record-link.ProseMirror-selectednode")).ToBeVisibleAsync();
        await keyboard.PressAsync("Enter");

        await Assertions.Expect(host.Page).ToHaveURLAsync(new Regex($"/areas/{home.Id}$"));
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToContainTextAsync("Home");
        // Leaving the page saves what was typed.
        await WaitForAsync(async () => (await pages.GetContentAsync(notes)).Json.Contains(home.Id.ToString(), StringComparison.Ordinal));
        await Assert.That((await pages.GetContentAsync(notes)).Json).Contains(home.Id.ToString());
    }

    [Test]
    public async Task A_link_shows_its_target_s_current_title_says_when_it_is_archived_and_opens_by_a_click()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var notes = await pages.CreateAsync("Notes");
        var garden = await pages.CreateAsync("Garden");
        var shed = await pages.CreateAsync("Shed");
        await pages.SaveContentAsync(await pages.GetContentAsync(notes), System.Text.Encoding.UTF8.GetBytes(
            $$$"""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"recordLink","attrs":{"kind":"page","id":"{{{garden.Id}}}"}},{"type":"text","text":" and "},{"type":"recordLink","attrs":{"kind":"page","id":"{{{shed.Id}}}"}}]}]}"""));
        await pages.RenameAsync(garden, "Garden plans");
        await pages.ArchiveAsync(shed);

        await OpenAsync(host, notes);

        await Assertions.Expect(Editor(host).Locator("a.record-link")).ToHaveTextAsync(["Garden plans", "Shed (archived)"]);

        await Editor(host).Locator("a.record-link").First.ClickAsync();

        await Assertions.Expect(host.Page).ToHaveURLAsync(new Regex($"/pages/{garden.Id}$"));
        await Assertions.Expect(host.Page.Locator("#page-title")).ToHaveValueAsync("Garden plans");
    }

    [Test]
    public async Task A_web_link_opens_outside_the_app_by_Ctrl_click_or_Alt_Enter_and_a_plain_click_edits_it()
    {
        await using var host = await BrowserHost.StartAsync();
        // Nothing leaves this computer.
        await host.Context.RouteAsync("https://example.com/**", route => route.FulfillAsync(new() { Body = "The site" }));
        var pages = host.Services.GetRequiredService<PageService>();
        var notes = await pages.CreateAsync("Notes");
        await OpenAsync(host, notes);
        var keyboard = host.Page.Keyboard;
        await Editor(host).ClickAsync();
        await keyboard.TypeAsync("See [the garden site](https://example.com/garden) now");
        var link = Editor(host).Locator("a");
        await Assertions.Expect(link).ToHaveAttributeAsync("title", "https://example.com/garden\nCtrl+click or Alt+Enter to open");

        // Outside a link, the key does nothing; in one, it opens it.
        await keyboard.PressAsync("Alt+Enter");
        await Assert.That(host.Context.Pages.Count).IsEqualTo(1);
        for (var i = 0; i < " now".Length + 3; i++)
        {
            await keyboard.PressAsync("ArrowLeft");
        }

        var byKey = await host.Context.RunAndWaitForPageAsync(() => keyboard.PressAsync("Alt+Enter"));
        await byKey.WaitForURLAsync("https://example.com/garden");
        await byKey.CloseAsync();

        var byMouse = await host.Context.RunAndWaitForPageAsync(() => link.ClickAsync(new() { Modifiers = [KeyboardModifier.Control] }));
        await byMouse.WaitForURLAsync("https://example.com/garden");
        await byMouse.CloseAsync();

        // A plain click only puts the cursor in its text. It is away from the last one, so they aren't a double click.
        await link.ClickAsync(new() { Position = new() { X = 15, Y = 8 } });
        await keyboard.TypeAsync("!");
        await Assertions.Expect(link).ToHaveTextAsync(new System.Text.RegularExpressions.Regex("^th?e?!.*garden site$"));
        await Assert.That(host.Context.Pages.Count).IsEqualTo(1);
        await Assert.That(new Uri(host.Page.Url).AbsolutePath).IsEqualTo($"/pages/{notes.Id}");

        // The hint is only shown: the document keeps the link's own title, which it has none of.
        await Editor(host).BlurAsync();
        await Assertions.Expect(host.Page.Locator(".save-status")).ToHaveTextAsync("Saved");
        await WaitForAsync(async () => (await pages.GetContentAsync(notes)).Json.Contains('!', StringComparison.Ordinal));
        await Assert.That((await pages.GetContentAsync(notes)).Json).DoesNotContain("Ctrl+click");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!await condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }
    }

    private static async Task OpenAsync(BrowserHost host, LibraryPage page)
    {
        await host.OpenAsync($"/pages/{page.Id}");
        await host.Page.Locator(".ProseMirror").WaitForAsync();
    }

    private static ILocator Editor(BrowserHost host) => host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" });
}
