using Avysen.Core.Areas;
using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>
/// A menu opened from the margin of Pages or an Area (#222) is over the line that resizes the margin, takes every click on
/// its items, and a click outside it closes it and does nothing else, wherever on the screen that click is.
/// </summary>
public class MarginMenuTests
{
    [Test]
    public async Task A_row_menus_items_take_the_click_where_the_resize_line_crosses_them()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        await pages.CreateAsync("Garden");
        await pages.CreateAsync("Shed");
        await host.OpenAsync("/pages");
        var before = await MarginWidthAsync(host);

        await OpenRowMenuAsync(host, "Shed");
        await ClickItemAtTheLineAsync(host, "Move to…");

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Dialog, new() { Name = "Move “Shed” to…" })).ToBeVisibleAsync();
        await Assert.That(await MarginWidthAsync(host)).IsEqualTo(before);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task The_areas_menu_items_take_the_click_where_the_resize_line_crosses_them()
    {
        await using var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        await host.OpenAsync($"/areas/{home.Id}");
        var before = await MarginWidthAsync(host);

        await host.Page.Locator(".area-margin").GetByRole(AriaRole.Button, new() { Name = "Actions for Home" }).ClickAsync();
        await ClickItemAtTheLineAsync(host, "Settings…");

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Dialog, new() { Name = "Home settings" })).ToBeVisibleAsync();
        await Assert.That(await MarginWidthAsync(host)).IsEqualTo(before);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task The_line_is_not_drawn_through_an_open_menu()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Services.GetRequiredService<PageService>().CreateAsync("Shed");
        await host.OpenAsync("/pages");
        await OpenRowMenuAsync(host, "Shed");
        var item = await ItemOverTheLineAsync(host, "Move to…");

        // What is at the point is the item, not the separator beneath it.
        await Assert.That(await host.Page.EvaluateAsync<string>(
            "([x, y]) => document.elementFromPoint(x, y).closest('[role=menuitem], [role=separator]')?.getAttribute('role')",
            new[] { (double)item.X, (double)item.Y })).IsEqualTo("menuitem");
    }

    [Test]
    public async Task A_press_on_the_line_outside_the_menu_closes_it_and_does_not_start_a_resize()
    {
        await using var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        await host.OpenAsync($"/areas/{home.Id}");
        var separator = host.Page.GetByRole(AriaRole.Separator, new() { Name = "Resize the margin" });
        var width = await separator.GetAttributeAsync("aria-valuenow");
        await host.Page.Locator(".area-margin").GetByRole(AriaRole.Button, new() { Name = "Actions for Home" }).ClickAsync();
        var menu = (await host.Page.GetByRole(AriaRole.Menu).BoundingBoxAsync())!;
        var line = (await separator.BoundingBoxAsync())!;

        // Below the menu, on the line.
        var x = (float)(line.X + line.Width / 2);
        var y = (float)(menu.Y + menu.Height + 40);
        await DragAsync(host, x, y);

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menu)).ToHaveCountAsync(0);
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", width!);

        // The press was used up closing the menu: the line takes the next one.
        await DragAsync(host, x, y);
        await Assertions.Expect(separator).Not.ToHaveAttributeAsync("aria-valuenow", width!);
    }

    [Test]
    public async Task A_click_on_the_sidebar_closes_the_menu_and_goes_nowhere()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Services.GetRequiredService<PageService>().CreateAsync("Shed");
        await host.OpenAsync("/pages");
        await OpenRowMenuAsync(host, "Shed");
        var link = host.Page.Locator(".sidebar").GetByRole(AriaRole.Link, new() { Name = "Today" }).First;
        var box = (await link.BoundingBoxAsync())!;

        await host.Page.Mouse.ClickAsync((float)(box.X + box.Width / 2), (float)(box.Y + box.Height / 2));

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menu)).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/pages$"));
    }

    [Test]
    public async Task A_click_on_the_windows_strip_closes_the_menu_and_does_nothing_else()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Services.GetRequiredService<PageService>().CreateAsync("Shed");
        // As the desktop app's shell offers them.
        await host.Page.AddInitScriptAsync("""
            window.__closed = 0;
            window.avysen = {
              minimizeWindow() {}, toggleMaximizeWindow() {}, closeWindow() { window.__closed++; },
              getWindowState: async () => ({ maximized: false, focused: true }),
              onWindowState: () => () => {},
            };
            """);
        await host.OpenAsync("/pages");
        var close = host.Page.GetByRole(AriaRole.Button, new() { Name = "Close", Exact = true });
        await Assertions.Expect(close).ToBeVisibleAsync();
        await OpenRowMenuAsync(host, "Shed");
        var box = (await close.BoundingBoxAsync())!;

        await host.Page.Mouse.ClickAsync((float)(box.X + box.Width / 2), (float)(box.Y + box.Height / 2));

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menu)).ToHaveCountAsync(0);
        await Assert.That(await host.Page.EvaluateAsync<int>("() => window.__closed")).IsEqualTo(0);
    }

    [Test]
    public async Task Below_900_px_the_drawer_menu_still_takes_its_clicks()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Services.GetRequiredService<PageService>().CreateAsync("Shed");
        await host.Page.SetViewportSizeAsync(640, 480);
        await host.OpenAsync("/pages");
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Pages", Exact = true }).ClickAsync();

        await OpenRowMenuAsync(host, "Shed");
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Move to…" }).ClickAsync();

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Dialog, new() { Name = "Move “Shed” to…" })).ToBeVisibleAsync();
    }

    private static async Task OpenRowMenuAsync(BrowserHost host, string title)
    {
        await host.Page.GetByRole(AriaRole.Treeitem, new() { Name = title, Exact = true }).HoverAsync();
        await host.Page.GetByRole(AriaRole.Button, new() { Name = $"Actions for {title}" }).ClickAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menu)).ToBeVisibleAsync();
    }

    // The point on an item's label that is level with the separator's centre: where a press used to start a resize.
    private static async Task<(float X, float Y)> ItemOverTheLineAsync(BrowserHost host, string name)
    {
        var item = (await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = name }).BoundingBoxAsync())!;
        var line = (await host.Page.GetByRole(AriaRole.Separator, new() { Name = "Resize the margin" }).BoundingBoxAsync())!;
        var x = (float)(line.X + line.Width / 2);
        await Assert.That(x).IsGreaterThan((float)item.X);
        await Assert.That(x).IsLessThan((float)(item.X + item.Width));
        return (x, (float)(item.Y + item.Height / 2));
    }

    private static async Task ClickItemAtTheLineAsync(BrowserHost host, string name)
    {
        var (x, y) = await ItemOverTheLineAsync(host, name);
        await host.Page.Mouse.MoveAsync(x, y);
        await host.Page.Mouse.DownAsync();
        await host.Page.Mouse.UpAsync();
    }

    private static async Task DragAsync(BrowserHost host, float x, float y)
    {
        await host.Page.Mouse.MoveAsync(x, y);
        await host.Page.Mouse.DownAsync();
        await host.Page.Mouse.MoveAsync(x + 40, y, new MouseMoveOptions { Steps = 5 });
        await host.Page.Mouse.UpAsync();
    }

    private static async Task<double> MarginWidthAsync(BrowserHost host) =>
        (await host.Page.Locator(".margin-panel").BoundingBoxAsync())!.Width;
}
