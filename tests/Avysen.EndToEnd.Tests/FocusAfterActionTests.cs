using Avysen.Core.Areas;
using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>
/// Where keyboard focus goes after a menu closes, a row or an Area goes away, a dialog is saved and the drawer is used
/// (#223), in a real browser. Everything is done from the keyboard with the pointer away from the rows, as the buttons
/// at the end of a row are hidden until it is pointed at or focused.
/// </summary>
public class FocusAfterActionTests
{
    [Test]
    [Arguments("Escape")]
    [Arguments("Tab")]
    public async Task Closing_a_page_rows_menu_with_Escape_or_Tab_puts_focus_back_on_its_button(string key)
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Services.GetRequiredService<PageService>().CreateAsync("Garden");
        await host.OpenAsync("/pages");
        await OpenRowMenuAsync(host, "Garden");

        await host.Page.Keyboard.PressAsync(key);

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menu)).ToHaveCountAsync(0);
        await Assertions.Expect(MenuButton(host, "Garden")).ToBeFocusedAsync();
    }

    [Test]
    public async Task Clicking_away_from_an_open_rows_menu_puts_focus_back_on_its_button()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Services.GetRequiredService<PageService>().CreateAsync("Garden");
        await host.OpenAsync("/pages");
        await OpenRowMenuAsync(host, "Garden");

        await host.Page.Mouse.ClickAsync(1000, 600);

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menu)).ToHaveCountAsync(0);
        await Assertions.Expect(MenuButton(host, "Garden")).ToBeFocusedAsync();
    }

    [Test]
    [Arguments("Archive", "Beta", "Gamma")]
    [Arguments("Delete", "Beta", "Gamma")]
    [Arguments("Archive", "Gamma", "Beta")]
    [Arguments("Delete", "Gamma", "Beta")]
    public async Task Archiving_or_deleting_a_page_moves_focus_to_the_next_row_or_else_the_previous_one(string action, string page, string focused)
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        await pages.CreateAsync("Alpha");
        await pages.CreateAsync("Beta");
        await pages.CreateAsync("Gamma");
        await host.OpenAsync("/pages");
        await Assertions.Expect(Row(host, "Gamma")).ToBeVisibleAsync();
        await OpenRowMenuAsync(host, page);

        await ChooseAsync(host, action);

        await Assertions.Expect(Row(host, page)).ToHaveCountAsync(0);
        await Assertions.Expect(Row(host, focused)).ToBeFocusedAsync();
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Undoing_a_delete_puts_focus_back_where_it_was_before_the_toast()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        await pages.CreateAsync("Alpha");
        await pages.CreateAsync("Beta");
        await pages.CreateAsync("Gamma");
        await host.OpenAsync("/pages");
        await Assertions.Expect(Row(host, "Gamma")).ToBeVisibleAsync();
        await OpenRowMenuAsync(host, "Beta");
        await ChooseAsync(host, "Delete");
        await Assertions.Expect(Row(host, "Gamma")).ToBeFocusedAsync();

        // The toast is the last thing in the page, so Tab from the tree gets there in the end.
        var undo = host.Page.Locator(".toast").GetByRole(AriaRole.Button, new() { Name = "Undo" });
        await undo.FocusAsync();
        await host.Page.Keyboard.PressAsync("Enter");

        await Assertions.Expect(Row(host, "Beta")).ToBeVisibleAsync();
        await Assertions.Expect(Row(host, "Gamma")).ToBeFocusedAsync();
    }

    [Test]
    public async Task Hiding_a_page_in_an_Area_moves_focus_to_the_previous_row_when_none_follows()
    {
        await using var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        var pages = host.Services.GetRequiredService<PageService>();
        var renovation = await pages.CreateAsync("Home renovation");
        await pages.CreateAsync("Bathroom", renovation.Id);
        await pages.AddToAreaAsync(renovation, home.Id);
        await host.OpenAsync($"/areas/{home.Id}");
        var margin = host.Page.Locator(".area-margin");
        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem)).ToHaveCountAsync(2);
        await OpenRowMenuAsync(host, "Bathroom");

        await ChooseAsync(host, "Hide in Home");

        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem)).ToHaveCountAsync(1);
        await Assertions.Expect(Row(host, "Home renovation")).ToBeFocusedAsync();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Saving_an_Areas_settings_puts_focus_back_on_its_menu_button(bool withTheButton)
    {
        await using var host = await BrowserHost.StartAsync();
        var areas = host.Services.GetRequiredService<AreaService>();
        await areas.CreateAsync("Gardn");
        await host.OpenAsync("/inbox");

        await OpenAreaMenuAsync(host, "Gardn");
        await ChooseAsync(host, "Settings…");
        var dialog = host.Page.GetByRole(AriaRole.Dialog);
        await Assertions.Expect(dialog.GetByLabel("Name")).ToBeFocusedAsync();
        await dialog.GetByLabel("Name").FillAsync("Garden");
        if (withTheButton)
        {
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        }
        else
        {
            await host.Page.Keyboard.PressAsync("Enter");
        }

        await Assertions.Expect(dialog).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Button, new() { Name = "Actions for Garden" })).ToBeFocusedAsync();
    }

    [Test]
    public async Task Saving_an_Areas_settings_with_a_new_parent_puts_focus_back_on_its_menu_button()
    {
        await using var host = await BrowserHost.StartAsync();
        var areas = host.Services.GetRequiredService<AreaService>();
        var work = await areas.CreateAsync("Work");
        await areas.CreateAsync("Garden");
        await host.OpenAsync("/inbox");

        await OpenAreaMenuAsync(host, "Garden");
        await ChooseAsync(host, "Settings…");
        var dialog = host.Page.GetByRole(AriaRole.Dialog);
        await dialog.GetByLabel("Inside").SelectOptionAsync(work.Id.ToString());
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Save" }).FocusAsync();
        await host.Page.Keyboard.PressAsync("Enter");

        await Assertions.Expect(dialog).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Button, new() { Name = "Actions for Garden" })).ToBeFocusedAsync();
    }

    [Test]
    public async Task Renaming_an_Area_so_that_it_moves_in_the_list_keeps_focus_on_its_menu_button()
    {
        await using var host = await BrowserHost.StartAsync();
        var areas = host.Services.GetRequiredService<AreaService>();
        await areas.CreateAsync("Alpha");
        await areas.CreateAsync("Beta");
        await host.OpenAsync("/inbox");

        await OpenAreaMenuAsync(host, "Alpha");
        await ChooseAsync(host, "Settings…");
        var dialog = host.Page.GetByRole(AriaRole.Dialog);
        await dialog.GetByLabel("Name").FillAsync("Zulu");
        await host.Page.Keyboard.PressAsync("Enter");

        await Assertions.Expect(dialog).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Button, new() { Name = "Actions for Zulu" })).ToBeFocusedAsync();
    }

    [Test]
    public async Task Moving_an_Area_inside_another_with_Move_to_keeps_focus_on_its_menu_button()
    {
        await using var host = await BrowserHost.StartAsync();
        var areas = host.Services.GetRequiredService<AreaService>();
        var home = await areas.CreateAsync("Home");
        await areas.CreateAsync("Shed");
        await host.OpenAsync("/inbox");

        await OpenAreaMenuAsync(host, "Shed");
        await ChooseAsync(host, "Move to…");
        var dialog = host.Page.GetByRole(AriaRole.Dialog);
        await dialog.GetByLabel("Move into").SelectOptionAsync(home.Id.ToString());
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Move" }).FocusAsync();
        await host.Page.Keyboard.PressAsync("Enter");

        await Assertions.Expect(dialog).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.Locator(".area-tree .area-tree .area-row")).ToHaveCountAsync(1);
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Button, new() { Name = "Actions for Shed" })).ToBeFocusedAsync();
    }

    [Test]
    public async Task Deleting_an_Area_from_the_Areas_page_in_the_rail_moves_focus_to_the_next_Area()
    {
        await using var host = await BrowserHost.StartAsync();
        var areas = host.Services.GetRequiredService<AreaService>();
        await areas.CreateAsync("Home");
        await areas.CreateAsync("Work");
        await host.Page.SetViewportSizeAsync(640, 480);
        await host.OpenAsync("/areas");
        var list = host.Page.Locator(".area-list");
        await list.GetByRole(AriaRole.Link, new() { Name = "Home" }).FocusAsync();
        await host.Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(MenuButton(host, "Home")).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menu)).ToBeVisibleAsync();

        // The menu opens on its first item, which takes focus once it has been drawn. A key pressed before then goes to
        // the button, not the menu.
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menuitem).First).ToBeFocusedAsync();

        await ChooseAsync(host, "Delete");

        await Assertions.Expect(MenuButton(host, "Home")).ToHaveCountAsync(0);
        await Assertions.Expect(list.GetByRole(AriaRole.Link, new() { Name = "Work" })).ToBeFocusedAsync();
    }

    [Test]
    [Arguments("Delete", "Home", "Work")]
    [Arguments("Archive", "Home", "Work")]
    [Arguments("Delete", "Work", "Home")]
    public async Task Deleting_or_archiving_an_Area_in_the_sidebar_moves_focus_to_the_next_Area_or_else_the_previous_one(string action, string area, string focused)
    {
        await using var host = await BrowserHost.StartAsync();
        var areas = host.Services.GetRequiredService<AreaService>();
        await areas.CreateAsync("Home");
        await areas.CreateAsync("Work");
        await host.OpenAsync("/inbox");
        await OpenAreaMenuAsync(host, area);

        await ChooseAsync(host, action);

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Button, new() { Name = $"Actions for {area}" })).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.Locator(".sidebar .area-row a", new() { HasTextRegex = new($"^{focused}$") })).ToBeFocusedAsync();
    }

    [Test]
    public async Task Deleting_the_only_Area_moves_focus_to_the_Areas_link()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        await host.OpenAsync("/inbox");
        await OpenAreaMenuAsync(host, "Home");

        await ChooseAsync(host, "Delete");

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Button, new() { Name = "Actions for Home" })).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.Locator(".sidebar .area-row.heading a")).ToBeFocusedAsync();
    }

    [Test]
    public async Task Choosing_a_page_with_Enter_in_the_drawer_closes_it_and_leaves_focus_on_its_button()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        await pages.CreateAsync("Alpha");
        await pages.CreateAsync("Beta");
        await host.Page.SetViewportSizeAsync(640, 480);
        await host.OpenAsync("/pages");
        var button = host.Page.GetByRole(AriaRole.Button, new() { Name = "Pages", Exact = true });

        await button.FocusAsync();
        await host.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(host.Page.Locator(".margin-panel").Locator(":focus")).ToHaveCountAsync(1);
        await Row(host, "Alpha").FocusAsync();
        await host.Page.Keyboard.PressAsync("ArrowDown");
        await Assertions.Expect(Row(host, "Beta")).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Enter");

        await Assertions.Expect(host.Page).ToHaveTitleAsync("Beta · Avysen");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Tree, new() { Name = "Pages" })).ToBeHiddenAsync();
        await Assertions.Expect(button).ToBeFocusedAsync();
    }

    [Test]
    public async Task Choosing_a_page_with_Enter_in_an_Areas_drawer_leaves_focus_on_its_button()
    {
        await using var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        var pages = host.Services.GetRequiredService<PageService>();
        var plan = await pages.CreateAsync("Garden plan");
        await pages.AddToAreaAsync(plan, home.Id);
        await host.Page.SetViewportSizeAsync(640, 480);
        await host.OpenAsync($"/areas/{home.Id}");
        var button = host.Page.GetByRole(AriaRole.Button, new() { Name = "Home", Exact = true });

        await button.FocusAsync();
        await host.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(host.Page.Locator(".margin-panel").Locator(":focus")).ToHaveCountAsync(1);
        await Row(host, "Garden plan").FocusAsync();
        await host.Page.Keyboard.PressAsync("Enter");

        await Assertions.Expect(host.Page).ToHaveTitleAsync("Garden plan · Avysen");
        await Assertions.Expect(button).ToBeFocusedAsync();
    }

    private static ILocator Row(BrowserHost host, string title) => host.Page.GetByRole(AriaRole.Treeitem, new() { Name = title, Exact = true });

    private static ILocator MenuButton(BrowserHost host, string title) => host.Page.GetByRole(AriaRole.Button, new() { Name = $"Actions for {title}" });

    /// <summary>Tabs from a tree row to its ⋯ and opens the menu. The pointer stays away, so the row is only focused.</summary>
    private static async Task OpenRowMenuAsync(BrowserHost host, string title)
    {
        await host.Page.Mouse.MoveAsync(1000, 600);
        await Row(host, title).FocusAsync();
        // The ⋯ is the last button in the row: after + in the page tree, and alone in an Area's.
        for (var buttons = await Row(host, title).Locator("button").CountAsync(); buttons > 0; buttons--)
        {
            await host.Page.Keyboard.PressAsync("Tab");
        }

        await Assertions.Expect(MenuButton(host, title)).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menu)).ToBeVisibleAsync();

        // The menu opens on its first item, which takes focus once it has been drawn. A key pressed before then goes to
        // the button, not the menu.
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menuitem).First).ToBeFocusedAsync();
    }

    /// <summary>Tabs from an Area's link in the sidebar to its ⋯ and opens the menu.</summary>
    private static async Task OpenAreaMenuAsync(BrowserHost host, string area)
    {
        await host.Page.Mouse.MoveAsync(1000, 600);
        await host.Page.Locator(".sidebar .area-row a", new() { HasTextRegex = new($"^{area}$") }).FocusAsync();
        await host.Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(MenuButton(host, area)).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menu)).ToBeVisibleAsync();

        // The menu opens on its first item, which takes focus once it has been drawn. A key pressed before then goes to
        // the button, not the menu.
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menuitem).First).ToBeFocusedAsync();
    }

    /// <summary>Moves down the open menu to an item, a key at a time, and chooses it with Enter.</summary>
    private static async Task ChooseAsync(BrowserHost host, string item)
    {
        var items = host.Page.GetByRole(AriaRole.Menu).GetByRole(AriaRole.Menuitem);
        await Assertions.Expect(items.First).ToBeVisibleAsync();
        var labels = (await items.AllTextContentsAsync()).Select(label => label.Trim()).ToList();
        var index = labels.IndexOf(item);
        await Assert.That(index).IsGreaterThanOrEqualTo(0);
        await Assertions.Expect(items.First).ToBeFocusedAsync();
        for (var step = 1; step <= index; step++)
        {
            await host.Page.Keyboard.PressAsync("ArrowDown");
            await Assertions.Expect(items.Nth(step)).ToBeFocusedAsync();
        }

        await host.Page.Keyboard.PressAsync("Enter");
    }
}
