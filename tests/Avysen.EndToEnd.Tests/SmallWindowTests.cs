using Avysen.Core.Areas;
using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>
/// Every control stays visible, readable and reachable in the smallest window, 640 × 480 px, and with text at 200% (#229).
/// Larger text is the browser's default text size doubled, which counts as a narrower window as well as bigger text. These
/// check where things are, not how they look.
/// </summary>
public class SmallWindowTests
{
    private const int Width = 640;
    private const int Height = 480;

    [Test]
    [Arguments(1.0)]
    [Arguments(2.0)]
    public async Task The_Move_to_dialog_is_no_taller_than_the_window_its_list_scrolls_inside_it_and_Cancel_stays_in_view(double textSize)
    {
        await using var host = await StartAsync(textSize);
        await SeedPagesAsync(host, 30);
        await host.OpenAsync("/pages");
        await OpenDrawerAsync(host, "Pages");
        await OpenRowMenuAsync(host, "Shed");
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Move to…" }).ClickAsync();
        var dialog = host.Page.GetByRole(AriaRole.Dialog, new() { Name = "Move “Shed” to…" });
        var targets = dialog.GetByRole(AriaRole.List, new() { Name = "Move to" });
        await Assertions.Expect(targets).ToBeVisibleAsync();

        await AssertInWindowAsync(host, dialog);
        await AssertInWindowAsync(host, dialog.GetByRole(AriaRole.Button, new() { Name = "Cancel" }));
        await AssertScrollsAsync(targets);

        // Every page in the list can be reached by scrolling it, with the dialog where it was.
        var before = await Box(dialog);
        var last = targets.GetByRole(AriaRole.Button).Last;
        await targets.EvaluateAsync("e => { e.scrollTop = e.scrollHeight; }");
        await AssertInWindowAsync(host, last);
        // Its bottom is level with the list's: scrolled as far as it goes, the last page is the one in view.
        var row = await Box(last);
        var list = await Box(targets);
        await Assert.That(row.Y + row.Height).IsLessThanOrEqualTo(list.Y + list.Height + 0.5);
        await Assert.That(row.Y + row.Height).IsGreaterThan(list.Y);
        await Assert.That((await Box(dialog)).Y).IsEqualTo(before.Y);
    }

    [Test]
    [Arguments(1.0)]
    [Arguments(2.0)]
    public async Task The_Add_pages_dialog_is_no_taller_than_the_window_and_its_tree_scrolls_inside_it(double textSize)
    {
        await using var host = await StartAsync(textSize);
        await SeedPagesAsync(host, 30);
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        await host.OpenAsync($"/areas/{home.Id}");
        await OpenDrawerAsync(host, "Home");
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Add pages to Home" }).ClickAsync();
        var dialog = host.Page.GetByRole(AriaRole.Dialog, new() { Name = "Add pages to Home" });
        var tree = dialog.GetByRole(AriaRole.Tree);
        await Assertions.Expect(tree).ToBeVisibleAsync();

        await AssertInWindowAsync(host, dialog);
        await AssertScrollsAsync(dialog.Locator(".tree").First);

        // A dialog with more in it than the room leaves scrolls, and Done is reached by it.
        var done = dialog.GetByRole(AriaRole.Button, new() { Name = "Done" });
        await done.ScrollIntoViewIfNeededAsync();
        await AssertInWindowAsync(host, done);
        await AssertInWindowAsync(host, dialog);
    }

    [Test]
    [Arguments(1.0, "Settings…", "Home settings")]
    [Arguments(2.0, "Settings…", "Home settings")]
    [Arguments(1.0, "Move to…", "Move “Home” to…")]
    [Arguments(2.0, "Move to…", "Move “Home” to…")]
    public async Task An_Area_dialog_is_no_taller_than_the_window_and_its_buttons_can_be_reached(double textSize, string item, string name)
    {
        await using var host = await StartAsync(textSize);
        var areas = host.Services.GetRequiredService<AreaService>();
        var home = await areas.CreateAsync("Home");
        await areas.CreateAsync("Work");
        await host.OpenAsync($"/areas/{home.Id}");
        await OpenDrawerAsync(host, "Home");
        await host.Page.Locator(".area-margin").GetByRole(AriaRole.Button, new() { Name = "Actions for Home" }).ClickAsync();
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = item }).ClickAsync();
        var dialog = host.Page.GetByRole(AriaRole.Dialog, new() { Name = name });
        await Assertions.Expect(dialog).ToBeVisibleAsync();

        await AssertInWindowAsync(host, dialog);
        foreach (var button in await dialog.GetByRole(AriaRole.Button).AllAsync())
        {
            await button.ScrollIntoViewIfNeededAsync();
            await AssertInWindowAsync(host, button);
        }

        await AssertInWindowAsync(host, dialog);
    }

    [Test]
    [Arguments(1.0)]
    [Arguments(2.0)]
    public async Task Nothing_in_the_rail_is_covered_and_every_item_can_be_scrolled_to(double textSize)
    {
        await using var host = await StartAsync(textSize);
        await host.OpenAsync("/");
        var items = host.Page.Locator(".sidebar").Locator("a, button").Filter(new() { Visible = true });
        var count = await items.CountAsync();
        await Assert.That(count).IsGreaterThan(8);

        // As it opens, whatever is in the window is not under anything else.
        for (var i = 0; i < count; i++)
        {
            var box = await items.Nth(i).BoundingBoxAsync();
            if (box is { } shown && shown.Y >= 0 && shown.Y + shown.Height <= Height)
            {
                await AssertNotCoveredAsync(host, items.Nth(i));
            }
        }

        // And each can be brought into the window, the last as well as the first.
        for (var i = 0; i < count; i++)
        {
            await items.Nth(i).ScrollIntoViewIfNeededAsync();
            await AssertInWindowAsync(host, items.Nth(i));
            await AssertNotCoveredAsync(host, items.Nth(i));
        }
    }

    [Test]
    [Arguments(1.0)]
    [Arguments(2.0)]
    public async Task A_menu_opened_low_in_the_window_shows_its_last_item_without_scrolling(double textSize)
    {
        await using var host = await StartAsync(textSize);
        await SeedPagesAsync(host, 4);
        await host.OpenAsync("/pages");
        await OpenDrawerAsync(host, "Pages");
        var last = host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Reference page number 04", Exact = true });
        await last.ScrollIntoViewIfNeededAsync();

        await OpenRowMenuAsync(host, "Reference page number 04");

        var menu = host.Page.GetByRole(AriaRole.Menu);
        var items = menu.GetByRole(AriaRole.Menuitem);
        var delete = items.Last;
        await Assertions.Expect(delete).ToHaveAccessibleNameAsync("Delete");
        await AssertInWindowAsync(host, menu);
        await AssertInWindowAsync(host, delete);
        await AssertWithinAsync(delete, menu);
        await AssertNotCoveredAsync(host, delete);
        foreach (var item in await items.AllAsync())
        {
            await AssertWithinAsync(item, menu);
        }
    }

    [Test]
    public async Task A_menu_taller_than_the_window_scrolls_and_stays_inside_it()
    {
        await using var host = await StartAsync(1);
        await SeedPagesAsync(host, 4);
        await host.OpenAsync("/pages");
        await OpenDrawerAsync(host, "Pages");
        await host.Page.SetViewportSizeAsync(Width, 160);
        await OpenRowMenuAsync(host, "Reference page number 04");

        var menu = host.Page.GetByRole(AriaRole.Menu);
        await AssertInWindowAsync(host, menu, 160);
        await AssertScrollsAsync(menu);
        var delete = menu.GetByRole(AriaRole.Menuitem).Last;
        await delete.ScrollIntoViewIfNeededAsync();
        await AssertInWindowAsync(host, delete, 160);
    }

    [Test]
    [Arguments(1.0)]
    [Arguments(2.0)]
    public async Task A_new_page_made_from_the_drawer_has_the_cursor_in_its_title_and_the_ring_stays_clear_of_the_window_edge(double textSize)
    {
        await using var host = await StartAsync(textSize);
        await host.OpenAsync("/pages");
        await OpenDrawerAsync(host, "Pages");

        await host.Page.GetByRole(AriaRole.Button, new() { Name = "New page", Exact = true }).ClickAsync();

        var title = host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Title", Exact = true });
        await Assertions.Expect(title).ToBeFocusedAsync();
        var box = await Box(title);
        // The 2 px outline stands 2 px off the field: it is that far from the edge, and then some room.
        await Assert.That(box.X + box.Width + 4).IsLessThanOrEqualTo(Width - 8);
        await Assert.That(box.X).IsGreaterThanOrEqualTo(4);
    }

    [Test]
    [Arguments(1.0)]
    [Arguments(2.0)]
    public async Task A_title_too_long_for_its_field_ends_in_an_ellipsis_and_the_field_stays_inside_the_window(double textSize)
    {
        await using var host = await StartAsync(textSize);
        var page = await host.Services.GetRequiredService<PageService>().CreateAsync("Planning the autumn vegetable garden and the greenhouse repairs");
        await host.OpenAsync($"/pages/{page.Id}");
        var title = host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Title", Exact = true });

        await AssertInWindowAsync(host, title);
        await Assert.That(await title.EvaluateAsync<bool>("e => e.scrollWidth > e.clientWidth")).IsTrue();
        await Assert.That(await title.EvaluateAsync<string>("e => getComputedStyle(e).textOverflow")).IsEqualTo("ellipsis");
    }

    [Test]
    public async Task The_resizable_margin_grows_with_the_text_in_it_and_dragging_moves_it_by_the_same_amount_of_text()
    {
        // The margin's width as text sizes, without the line, which is 2 px at any size.
        double Em(double pixels, double text) => (pixels - 2) / text;

        await using var usual = await StartAsync(1, 1920, 1080);
        await usual.OpenAsync("/pages");
        var usualWidth = Em((await Box(usual.Page.Locator(".margin-panel"))).Width, 16);

        await using var large = await StartAsync(2, 1920, 1080);
        await large.OpenAsync("/pages");
        await large.Page.WaitForFunctionAsync("() => document.querySelector('.page').style.getPropertyValue('--margin-resized') !== ''");
        var largeBox = await Box(large.Page.Locator(".margin-panel"));
        await Assert.That(Em(largeBox.Width, 32)).IsEqualTo(usualWidth).Within(0.01);

        // The width kept is for the usual text size, so a drag of 64 px at twice the size is 32 of them.
        var separator = large.Page.GetByRole(AriaRole.Separator);
        var line = await Box(separator);
        await large.Page.Mouse.MoveAsync((float)(line.X + line.Width / 2), 300);
        await large.Page.Mouse.DownAsync();
        await large.Page.Mouse.MoveAsync((float)(line.X + line.Width / 2 + 64), 300, new MouseMoveOptions { Steps = 6 });
        await large.Page.Mouse.UpAsync();
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "302");
        await Assert.That(Em((await Box(large.Page.Locator(".margin-panel"))).Width, 32)).IsEqualTo(usualWidth + 32 / 16.0).Within(0.01);
    }

    private static async Task<BrowserHost> StartAsync(double textSize, int width = Width, int height = Height)
    {
        var host = await BrowserHost.StartAsync(textSize);
        await host.Page.SetViewportSizeAsync(width, height);
        return host;
    }

    private static async Task SeedPagesAsync(BrowserHost host, int references)
    {
        var pages = host.Services.GetRequiredService<PageService>();
        var garden = await pages.CreateAsync("Garden");
        await pages.CreateAsync("Shed", garden.Id);
        for (var i = 1; i <= references; i++)
        {
            await pages.CreateAsync($"Reference page number {i:00}");
        }
    }

    // The margin's tree is in a drawer at this width, opened by a button named for it.
    private static async Task OpenDrawerAsync(BrowserHost host, string name)
    {
        await host.Page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true }).ClickAsync();
        await Assertions.Expect(host.Page.Locator(".margin-panel").Locator(":focus")).ToHaveCountAsync(1);
    }

    private static async Task OpenRowMenuAsync(BrowserHost host, string title)
    {
        await host.Page.GetByRole(AriaRole.Treeitem, new() { Name = title, Exact = true }).HoverAsync();
        await host.Page.GetByRole(AriaRole.Button, new() { Name = $"Actions for {title}" }).ClickAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Menu)).ToBeVisibleAsync();
    }

    private sealed record Rect(double X, double Y, double Width, double Height);

    private static async Task<Rect> Box(ILocator element)
    {
        var box = await element.BoundingBoxAsync() ?? throw new InvalidOperationException("The element has no box.");
        return new Rect(box.X, box.Y, box.Width, box.Height);
    }

    // Wholly inside the window, which is what makes it reachable without scrolling the page or the backdrop.
    private static async Task AssertInWindowAsync(BrowserHost host, ILocator element, int height = Height)
    {
        var box = await Box(element);
        await Assert.That(box.X).IsGreaterThanOrEqualTo(0);
        await Assert.That(box.Y).IsGreaterThanOrEqualTo(0);
        await Assert.That(box.X + box.Width).IsLessThanOrEqualTo(Width);
        await Assert.That(box.Y + box.Height).IsLessThanOrEqualTo(height);
    }

    // Inside the box that holds it, so that its container isn't cutting it off.
    private static async Task AssertWithinAsync(ILocator inner, ILocator outer)
    {
        var inside = await Box(inner);
        var around = await Box(outer);
        await Assert.That(inside.Y).IsGreaterThanOrEqualTo(around.Y);
        await Assert.That(inside.Y + inside.Height).IsLessThanOrEqualTo(around.Y + around.Height + 0.5);
    }

    // Has more in it than it shows, and scrolls to the rest.
    private static async Task AssertScrollsAsync(ILocator element)
    {
        await Assert.That(await element.EvaluateAsync<bool>("e => e.scrollHeight > e.clientHeight")).IsTrue();
        await Assert.That(await element.EvaluateAsync<string>("e => getComputedStyle(e).overflowY")).IsEqualTo("auto");
    }

    // What is at the middle of the element, and near its top and bottom, is the element, not something laid over it, such as a
    // footer that covers half of it.
    private static async Task AssertNotCoveredAsync(BrowserHost host, ILocator element)
    {
        var box = await Box(element);
        foreach (var fraction in new[] { 0.15, 0.5, 0.85 })
        {
            var covering = await element.EvaluateAsync<string>(
                "(e, point) => { const at = document.elementFromPoint(point[0], point[1]); return e.contains(at) ? '' : (at?.outerHTML ?? 'nothing').slice(0, 160); }",
                new[] { box.X + box.Width / 2, box.Y + box.Height * fraction });
            await Assert.That(covering).IsEqualTo(string.Empty);
        }
    }
}
