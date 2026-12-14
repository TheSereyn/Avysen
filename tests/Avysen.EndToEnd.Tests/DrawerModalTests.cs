using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>
/// The margin's drawer below 900 px is modal while it is open (#228): the keyboard and screen readers can't reach
/// what is behind it, and one Escape does one thing. Everything is done at 640 px wide, from the keyboard.
/// </summary>
public class DrawerModalTests
{
    [Test]
    public async Task Tab_never_leaves_an_open_drawer_for_the_page_behind_it()
    {
        await using var host = await StartWithPagesAsync();
        await OpenDrawerAsync(host);

        for (var press = 0; press < 12; press++)
        {
            await host.Page.Keyboard.PressAsync("Tab");
            await Assert.That(await FocusIsBehindTheDrawerAsync(host)).IsFalse();
        }

        for (var press = 0; press < 12; press++)
        {
            await host.Page.Keyboard.PressAsync("Shift+Tab");
            await Assert.That(await FocusIsBehindTheDrawerAsync(host)).IsFalse();
        }
    }

    [Test]
    public async Task While_the_drawer_is_open_everything_but_it_is_inert_and_afterwards_nothing_is()
    {
        await using var host = await StartWithPagesAsync();
        await Assertions.Expect(host.Page.Locator("[inert]")).ToHaveCountAsync(0);

        var button = await OpenDrawerAsync(host);

        var panel = host.Page.Locator(".margin-panel");
        await Assertions.Expect(panel).ToHaveAttributeAsync("role", "dialog");
        await Assertions.Expect(panel).ToHaveAttributeAsync("aria-modal", "true");
        await Assertions.Expect(panel).ToHaveAccessibleNameAsync("Pages");
        await Assert.That(await IsInertAsync(panel)).IsFalse();
        await Assert.That(await IsInertAsync(host.Page.Locator(".sidebar"))).IsTrue();
        await Assert.That(await IsInertAsync(host.Page.Locator(".drawer-toggle"))).IsTrue();
        await Assert.That(await IsInertAsync(host.Page.Locator("[role=separator]"))).IsTrue();
        await Assert.That(await IsInertAsync(host.Page.Locator(".scrim"))).IsFalse();

        await host.Page.Keyboard.PressAsync("Escape");

        await Assertions.Expect(host.Page.Locator(".drawer-open")).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.Locator("[inert]")).ToHaveCountAsync(0);
        await Assertions.Expect(panel).Not.ToHaveAttributeAsync("role", "dialog");
        await Assertions.Expect(button).ToBeFocusedAsync();
    }

    [Test]
    public async Task Clicking_the_scrim_closes_the_drawer_and_frees_the_page()
    {
        await using var host = await StartWithPagesAsync();
        await OpenDrawerAsync(host);

        await host.Page.Mouse.ClickAsync(600, 400);

        await Assertions.Expect(host.Page.Locator(".drawer-open")).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.Locator("[inert]")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Escape_in_a_find_field_with_text_clears_it_and_leaves_the_drawer_open_and_a_second_Escape_closes_it()
    {
        await using var host = await StartWithPagesAsync();
        var button = await OpenDrawerAsync(host);
        var find = host.Page.GetByRole(AriaRole.Searchbox, new() { Name = "Find a page" });
        await find.FocusAsync();
        await host.Page.Keyboard.TypeAsync("alp");
        await Assertions.Expect(Rows(host)).ToHaveTextAsync(["Alpha"]);

        await host.Page.Keyboard.PressAsync("Escape");

        await Assertions.Expect(find).ToHaveValueAsync("");
        await Assertions.Expect(Rows(host)).ToHaveCountAsync(2);
        await Assertions.Expect(find).ToBeFocusedAsync();
        // Long enough for the drawer to have closed, had the key reached it.
        await Task.Delay(500);
        await Assertions.Expect(host.Page.Locator(".drawer-open")).ToHaveCountAsync(1);
        await Assertions.Expect(find).ToBeFocusedAsync();

        await host.Page.Keyboard.PressAsync("Escape");

        await Assertions.Expect(host.Page.Locator(".drawer-open")).ToHaveCountAsync(0);
        await Assertions.Expect(button).ToBeFocusedAsync();
    }

    [Test]
    public async Task Escape_in_an_empty_find_field_closes_the_drawer()
    {
        await using var host = await StartWithPagesAsync();
        var button = await OpenDrawerAsync(host);
        await host.Page.GetByRole(AriaRole.Searchbox, new() { Name = "Find a page" }).FocusAsync();

        await host.Page.Keyboard.PressAsync("Escape");

        await Assertions.Expect(host.Page.Locator(".drawer-open")).ToHaveCountAsync(0);
        await Assertions.Expect(button).ToBeFocusedAsync();
    }

    [Test]
    public async Task Every_list_item_in_the_tree_has_the_role_none_so_that_only_items_and_groups_are_in_it()
    {
        await using var host = await StartWithPagesAsync();
        await host.Page.SetViewportSizeAsync(1200, 800);
        await host.OpenAsync("/pages");
        await Assertions.Expect(Rows(host)).ToHaveCountAsync(2);

        var roles = await host.Page.Locator("[role=tree] li").EvaluateAllAsync<string[]>("items => items.map(item => item.getAttribute('role') ?? '')");

        // The rows, and the spacers above and below them that stand for the rows not drawn.
        await Assert.That(roles.Length).IsGreaterThanOrEqualTo(2);
        await Assert.That(roles.All(role => role == "none")).IsTrue();
    }

    private static async Task<BrowserHost> StartWithPagesAsync()
    {
        var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        await pages.CreateAsync("Alpha");
        await pages.CreateAsync("Beta");
        await host.Page.SetViewportSizeAsync(640, 480);
        await host.OpenAsync("/pages");
        return host;
    }

    private static async Task<ILocator> OpenDrawerAsync(BrowserHost host)
    {
        var button = host.Page.GetByRole(AriaRole.Button, new() { Name = "Pages", Exact = true });
        await button.FocusAsync();
        await host.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(host.Page.Locator(".margin-panel").Locator(":focus")).ToHaveCountAsync(1);
        return button;
    }

    private static ILocator Rows(BrowserHost host) => host.Page.GetByRole(AriaRole.Treeitem);

    // Behind the drawer is everything outside it. With nothing left to reach, focus may go to the window's own controls
    // or the document, which is not behind it.
    private static Task<bool> FocusIsBehindTheDrawerAsync(BrowserHost host) => host.Page.EvaluateAsync<bool>(
        "() => { const focused = document.activeElement; return !!focused && focused !== document.body && !focused.closest('.margin-panel'); }");

    private static Task<bool> IsInertAsync(ILocator element) => element.First.EvaluateAsync<bool>("node => !!node.closest('[inert]')");
}
