using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>A new page: made at once, named where it opens, and started from a template (#195) in a real browser.</summary>
public class NewPageTests
{
    private static ILocator Title(BrowserHost host) => host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Title", Exact = true });

    private static ILocator Editor(BrowserHost host) => host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" });

    private static ILocator Choice(BrowserHost host, string name) =>
        host.Page.Locator(".template-choices").GetByRole(AriaRole.Button, new() { Name = name });

    [Test]
    public async Task A_new_page_opens_untitled_with_the_cursor_in_its_title_and_the_templates_beneath_it()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.OpenAsync("/pages");

        await host.Page.GetByRole(AriaRole.Button, new() { Name = "New page", Exact = true }).ClickAsync();

        await Assertions.Expect(Title(host)).ToBeFocusedAsync();
        await Assertions.Expect(Title(host)).ToHaveValueAsync("");
        await Assertions.Expect(Title(host)).ToHaveAttributeAsync("placeholder", "Untitled");
        await Assertions.Expect(host.Page).ToHaveTitleAsync("Untitled · Avysen");
        await Assertions.Expect(host.Page.Locator(".template-choices button .name")).ToHaveTextAsync(["Note", "Reference", "Meeting", "Journal", "Decision"]);
        await Assertions.Expect(Choice(host, "Journal")).ToContainTextAsync("A dated entry.");
        // Typing starts the title, which is kept when the field is left.
        await host.Page.Keyboard.TypeAsync("Weekly sync");
        await Editor(host).ClickAsync();
        await Assertions.Expect(Title(host)).ToHaveValueAsync("Weekly sync");
        await Assertions.Expect(host.Page).ToHaveTitleAsync("Weekly sync · Avysen");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Choosing_a_template_fills_the_page_and_the_choices_go()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        await host.OpenAsync("/pages");
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "New page", Exact = true }).ClickAsync();
        await Assertions.Expect(Title(host)).ToBeFocusedAsync();
        await host.Page.Keyboard.TypeAsync("Weekly sync");

        await Choice(host, "Meeting").ClickAsync();

        await Assertions.Expect(Editor(host).Locator("h3")).ToHaveTextAsync(["Who's there", "Agenda", "Notes", "Actions"]);
        await Assertions.Expect(host.Page.Locator(".template-choices")).ToHaveCountAsync(0);
        await Assertions.Expect(Editor(host)).ToBeFocusedAsync();
        var page = (await pages.GetTreeAsync()).Single().Page;
        await Assert.That((page.Title, page.DocumentType)).IsEqualTo(("Weekly sync", DocumentType.Meeting));

        // Coming back to the page, they stay gone.
        await host.OpenAsync($"/pages/{page.Id}");
        await Assertions.Expect(Editor(host).Locator("h3").First).ToHaveTextAsync("Who's there");
        await Assertions.Expect(host.Page.Locator(".template-choices")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task The_templates_can_be_reached_and_chosen_by_keyboard()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.OpenAsync("/pages");
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "New page", Exact = true }).ClickAsync();
        await Assertions.Expect(Title(host)).ToBeFocusedAsync();

        // Title, then the page's width, then the text, then each template in turn.
        await Assertions.Expect(Editor(host)).ToBeVisibleAsync();
        await host.Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Button, new() { Name = "Page width: Readable. Change it" })).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(Editor(host)).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(Choice(host, "Note")).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(Choice(host, "Reference")).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Enter");

        await Assertions.Expect(Editor(host).Locator("h3")).ToHaveTextAsync(["Summary", "Details", "Sources"]);
        await Assertions.Expect(Editor(host)).ToBeFocusedAsync();
    }

    [Test]
    public async Task Typing_in_the_page_dismisses_the_templates()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.OpenAsync("/pages");
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "New page", Exact = true }).ClickAsync();
        await Assertions.Expect(Title(host)).ToBeFocusedAsync();
        await Assertions.Expect(host.Page.Locator(".template-choices")).ToBeVisibleAsync();

        await Editor(host).ClickAsync();
        await host.Page.Keyboard.TypeAsync("Sow the beans");

        await Assertions.Expect(host.Page.Locator(".template-choices")).ToHaveCountAsync(0);
        await Assertions.Expect(Editor(host)).ToContainTextAsync("Sow the beans");
    }

    [Test]
    public async Task Choosing_Note_leaves_the_page_blank_with_the_cursor_in_it()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.OpenAsync("/pages");
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "New page", Exact = true }).ClickAsync();

        await Choice(host, "Note").ClickAsync();

        await Assertions.Expect(host.Page.Locator(".template-choices")).ToHaveCountAsync(0);
        await Assertions.Expect(Editor(host)).ToBeFocusedAsync();
        await host.Page.Keyboard.TypeAsync("Hello");
        await Assertions.Expect(Editor(host)).ToHaveTextAsync("Hello");
    }

    [Test]
    public async Task A_page_made_from_inside_another_opens_the_same_way_and_a_page_is_not_offered_its_type_again()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var garden = await pages.CreateAsync("Garden");
        await host.OpenAsync($"/pages/{garden.Id}");

        await host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Garden", Exact = true }).HoverAsync();
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "New page inside Garden" }).ClickAsync();

        await Assertions.Expect(Title(host)).ToBeFocusedAsync();
        await Assertions.Expect(host.Page.Locator(".template-choices")).ToBeVisibleAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Navigation, new() { Name = "Breadcrumbs" })).ToContainTextAsync("Garden");
        // The page doesn't say what type it is, and its page has no way to change it.
        await Assertions.Expect(host.Page.GetByLabel("Type")).ToHaveCountAsync(0);
    }
}
