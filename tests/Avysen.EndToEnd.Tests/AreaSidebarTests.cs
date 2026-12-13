using Avysen.Core.Areas;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>Making, editing, moving and deleting Areas from the sidebar (#198), in a real browser.</summary>
public class AreaSidebarTests
{
    [Test]
    public async Task The_plus_and_the_menu_show_on_hover_and_on_focus()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        await host.OpenAsync("/inbox");
        var heading = Row(host, "Areas");
        var home = Row(host, "Home");
        await Assertions.Expect(heading.Locator(".row-actions")).ToHaveCSSAsync("opacity", "0");
        await Assertions.Expect(home.Locator(".row-actions")).ToHaveCSSAsync("opacity", "0");

        await heading.HoverAsync();
        await Assertions.Expect(heading.Locator(".row-actions")).ToHaveCSSAsync("opacity", "1");
        await home.HoverAsync();
        await Assertions.Expect(home.Locator(".row-actions")).ToHaveCSSAsync("opacity", "1");
        await Assertions.Expect(heading.Locator(".row-actions")).ToHaveCSSAsync("opacity", "0");

        await host.Page.Mouse.MoveAsync(700, 400);
        await home.Locator("a").FocusAsync();
        await host.Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(home.GetByRole(AriaRole.Button, new() { Name = "Actions for Home" })).ToBeFocusedAsync();
        await Assertions.Expect(home.Locator(".row-actions")).ToHaveCSSAsync("opacity", "1");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task An_areas_menu_is_as_tall_as_its_items()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        await host.OpenAsync("/inbox");

        await Row(host, "Home").HoverAsync();
        await Row(host, "Home").GetByRole(AriaRole.Button, new() { Name = "Actions for Home" }).ClickAsync();

        var menu = host.Page.GetByRole(AriaRole.Menu);
        await Assertions.Expect(menu).ToBeVisibleAsync();
        var list = await menu.BoundingBoxAsync();
        var last = await menu.GetByRole(AriaRole.Menuitem).Last.BoundingBoxAsync();
        await Assert.That(list!.Y + list.Height - (last!.Y + last.Height)).IsLessThan(16);
    }

    [Test]
    public async Task Creating_an_area_and_one_inside_it_from_the_sidebar()
    {
        await using var host = await BrowserHost.StartAsync();
        var areas = host.Services.GetRequiredService<AreaService>();
        await host.OpenAsync("/inbox");

        await Row(host, "Areas").HoverAsync();
        await Row(host, "Areas").GetByRole(AriaRole.Button, new() { Name = "New area" }).ClickAsync();
        var dialog = host.Page.GetByRole(AriaRole.Dialog, new() { Name = "New area" });
        await Assertions.Expect(dialog.GetByLabel("Name")).ToBeFocusedAsync();
        await dialog.GetByLabel("Name").FillAsync("Home");
        await dialog.GetByLabel("Blue").CheckAsync();
        await host.Page.Keyboard.PressAsync("Enter");

        await Assertions.Expect(dialog).ToHaveCountAsync(0);
        await Assertions.Expect(Row(host, "Home")).ToBeVisibleAsync();
        var home = (await areas.GetTreeAsync()).Single().Area;
        await Assert.That(home.Colour).IsEqualTo(AreaColour.Blue);

        await Choose(host, "Home", "New area inside");
        await Assertions.Expect(dialog.GetByLabel("Inside")).ToHaveValueAsync(home.Id.ToString());
        await dialog.GetByLabel("Name").FillAsync("Garden");
        await host.Page.Keyboard.PressAsync("Enter");

        await Assertions.Expect(host.Page.Locator(".area-tree .area-tree .area-row")).ToHaveCountAsync(1);
        await Assert.That((await areas.GetTreeAsync()).Single().Children.Single().Area.Name).IsEqualTo("Garden");
        // Focus is back on the menu that opened the dialog.
        await Assertions.Expect(Row(host, "Home").GetByRole(AriaRole.Button, new() { Name = "Actions for Home" })).ToBeFocusedAsync();
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Editing_an_areas_name_colour_and_parent_in_its_settings()
    {
        await using var host = await BrowserHost.StartAsync();
        var areas = host.Services.GetRequiredService<AreaService>();
        var work = await areas.CreateAsync("Work");
        await areas.CreateAsync("Gardn");
        await host.OpenAsync("/inbox");

        await Choose(host, "Gardn", "Settings…");
        var dialog = host.Page.GetByRole(AriaRole.Dialog, new() { Name = "Gardn settings" });
        await dialog.GetByLabel("Name").FillAsync("Garden");
        await dialog.GetByLabel("Purple").CheckAsync();
        await dialog.GetByLabel("Inside").SelectOptionAsync(work.Id.ToString());
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();

        await Assertions.Expect(dialog).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.Locator(".area-tree .area-tree .area-row")).ToHaveTextAsync("Garden");
        await Assertions.Expect(host.Page.Locator(".area-tree .area-tree .area-colour-purple")).ToHaveCountAsync(1);
        var saved = (await areas.GetTreeAsync()).Single().Children.Single().Area;
        await Assert.That((saved.Name, saved.Colour)).IsEqualTo(("Garden", AreaColour.Purple));

        // Escape closes the dialog without saving.
        await Choose(host, "Garden", "Settings…");
        await host.Page.GetByRole(AriaRole.Dialog).GetByLabel("Name").FillAsync("Allotment");
        await host.Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);
        await Assert.That((await areas.GetTreeAsync()).Single().Children.Single().Area.Name).IsEqualTo("Garden");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Moving_an_area_with_Move_to_by_dragging_and_a_refused_cycle()
    {
        await using var host = await BrowserHost.StartAsync();
        var areas = host.Services.GetRequiredService<AreaService>();
        var home = await areas.CreateAsync("Home");
        await areas.CreateAsync("Work");
        var shed = await areas.CreateAsync("Shed");
        await host.OpenAsync("/inbox");

        // Move to…, by keyboard-reachable menu and dialog.
        await Choose(host, "Shed", "Move to…");
        var dialog = host.Page.GetByRole(AriaRole.Dialog, new() { Name = "Move “Shed” to…" });
        await dialog.GetByLabel("Move into").SelectOptionAsync(home.Id.ToString());
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Move" }).ClickAsync();
        await Assertions.Expect(host.Page.Locator(".area-tree .area-tree .area-row")).ToHaveTextAsync("Shed");
        await Assert.That((await areas.FindAsync(shed.Id))!.ParentId).IsEqualTo(home.Id);

        // Dragging Work onto Home.
        await Row(host, "Work").Locator("a").DragToAsync(Row(host, "Home"));
        await Assertions.Expect(host.Page.Locator(".area-tree .area-tree .area-row")).ToHaveCountAsync(2);
        var tree = await areas.GetTreeAsync();
        await Assert.That(tree.Single().Children.Select(node => node.Area.Name)).IsEquivalentTo(["Shed", "Work"]);

        // Dragging Home onto its own sub-area is refused, and nothing moves.
        await Row(host, "Home").Locator("a").DragToAsync(Row(host, "Shed"));
        await Assertions.Expect(host.Page.Locator(".toast")).ToContainTextAsync("can't be moved into itself or one of its own sub-areas");
        await Assert.That((await areas.FindAsync(home.Id))!.ParentId).IsNull();

        // Dragging a sub-area onto the Areas link brings it to the top level.
        await Row(host, "Shed").Locator("a").DragToAsync(Row(host, "Areas"));
        await Assertions.Expect(host.Page.Locator(".area-tree .area-tree .area-row")).ToHaveCountAsync(1);
        await Assert.That((await areas.FindAsync(shed.Id))!.ParentId).IsNull();
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Deleting_an_area_at_once_and_undoing_it()
    {
        await using var host = await BrowserHost.StartAsync();
        var areas = host.Services.GetRequiredService<AreaService>();
        var home = await areas.CreateAsync("Home");
        await areas.CreateAsync("Garden", home.Id);
        await host.OpenAsync($"/areas/{home.Id}");

        await Choose(host, "Home", "Delete");

        // No question first: the area and its sub-area are gone, and the open page has gone back to the list.
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);
        await Assertions.Expect(Row(host, "Home")).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/areas$"));
        await Assertions.Expect(host.Page.Locator(".toast")).ToContainTextAsync("“Home” moved to the trash");
        await Assert.That(await areas.GetTreeAsync()).IsEmpty();

        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Undo" }).ClickAsync();

        await Assertions.Expect(Row(host, "Home")).ToBeVisibleAsync();
        await Assertions.Expect(Row(host, "Garden")).ToBeVisibleAsync();
        await Assert.That(AreaService.Flatten(await areas.GetTreeAsync()).Count()).IsEqualTo(2);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task In_the_rail_the_Areas_page_offers_the_same_actions()
    {
        await using var host = await BrowserHost.StartAsync();
        var areas = host.Services.GetRequiredService<AreaService>();
        var home = await areas.CreateAsync("Home");
        await areas.CreateAsync("Garden", home.Id);
        await host.Page.SetViewportSizeAsync(640, 480);
        await host.OpenAsync("/areas");

        await Assertions.Expect(host.Page.Locator(".sidebar .area-tree").First).ToBeHiddenAsync();
        await Assertions.Expect(host.Page.Locator(".sidebar .row-actions").First).ToBeHiddenAsync();
        var menu = host.Page.GetByRole(AriaRole.Button, new() { Name = "Actions for Garden" });
        await Assertions.Expect(menu).ToBeVisibleAsync();
        await menu.ClickAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menuitem)).ToHaveTextAsync(["Settings…", "New area inside", "Move to…", "Archive", "Delete"]);
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Settings…" }).ClickAsync();
        var dialog = host.Page.GetByRole(AriaRole.Dialog, new() { Name = "Garden settings" });
        await dialog.GetByLabel("Name").FillAsync("Allotment");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();

        await Assertions.Expect(host.Page.Locator(".area-list").GetByRole(AriaRole.Link, new() { Name = "Allotment" })).ToBeVisibleAsync();
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task The_markers_are_under_the_folder_icon()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        await host.OpenAsync("/inbox");

        var icon = await Row(host, "Areas").Locator("a svg").BoundingBoxAsync();
        var marker = await Row(host, "Home").Locator(".marker").BoundingBoxAsync();

        await Assert.That(Math.Abs(marker!.X + marker.Width / 2 - (icon!.X + icon.Width / 2))).IsLessThan(1);
    }

    private static ILocator Row(BrowserHost host, string name) =>
        host.Page.Locator(".sidebar .area-row").Filter(new LocatorFilterOptions { Has = host.Page.Locator("a", new PageLocatorOptions { HasTextRegex = new($"^{name}$") }) });

    /// <summary>Opens an area's menu from the keyboard-reachable button and chooses an item.</summary>
    private static async Task Choose(BrowserHost host, string area, string item)
    {
        await Row(host, area).HoverAsync();
        await Row(host, area).GetByRole(AriaRole.Button, new() { Name = $"Actions for {area}" }).ClickAsync();
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = item, Exact = true }).ClickAsync();
    }
}
