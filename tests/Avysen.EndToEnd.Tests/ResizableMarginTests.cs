using Avysen.Core.Settings;
using Avysen.EndToEnd.Tests.TestPages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>The resizable margin, the tree in it and the drawer it becomes (#192), in a real browser.</summary>
public class ResizableMarginTests
{
    private const string Address = "/test/margin-tree";

    private static readonly SettingKey<int> _width = new("margin.margin-test.width", 0);

    [Test]
    public async Task Dragging_the_line_resizes_the_margin_within_its_limits_and_the_width_is_kept_after_a_restart()
    {
        await using var host = await BrowserHost.StartAsync();
        await OpenAsync(host);
        var separator = host.Page.GetByRole(AriaRole.Separator);
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "270");

        await DragAsync(host, 60);

        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "330");
        await Assert.That(await PanelWidthAsync(host)).IsEqualTo(330 + 2 + 12);
        await WaitForSettingAsync(host, 330);

        await DragAsync(host, 500);
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "420");
        await DragAsync(host, -800);
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "200");
        await Assert.That(await PanelWidthAsync(host)).IsEqualTo(200 + 2 + 12);

        await DragAsync(host, 90);
        await WaitForSettingAsync(host, 290);

        // A new page load is a new circuit, as a restart of the app is.
        await OpenAsync(host);
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "290");
        await Assert.That(await PanelWidthAsync(host)).IsEqualTo(290 + 2 + 12);
        await Assert.That(await ViolationsAsync(host)).IsEmpty();
    }

    [Test]
    public async Task The_separator_is_moved_by_the_arrow_keys_and_reset_by_a_double_click()
    {
        await using var host = await BrowserHost.StartAsync();
        await OpenAsync(host);
        var separator = host.Page.GetByRole(AriaRole.Separator);
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-orientation", "vertical");
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuemin", "200");
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuemax", "420");

        await host.Page.Keyboard.PressAsync("Tab");
        await FocusSeparatorAsync(host);
        await host.Page.Keyboard.PressAsync("ArrowRight");
        await host.Page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "302");
        await Assert.That(await PanelWidthAsync(host)).IsEqualTo(302 + 2 + 12);
        await host.Page.Keyboard.PressAsync("ArrowLeft");
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "286");
        await WaitForSettingAsync(host, 286);

        for (var i = 0; i < 10; i++)
        {
            await host.Page.Keyboard.PressAsync("ArrowLeft");
        }

        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "200");

        await separator.DblClickAsync();

        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "270");
        await Assert.That(await PanelWidthAsync(host)).IsEqualTo(270 + 2 + 12);
        await WaitForSettingAsync(host, 270);
        await Assert.That(await ViolationsAsync(host)).IsEmpty();
    }

    [Test]
    public async Task A_change_still_waiting_to_be_saved_is_kept_when_the_app_stops_and_nothing_is_written_after()
    {
        await using var host = await BrowserHost.StartAsync();
        await OpenAsync(host);
        var separator = host.Page.GetByRole(AriaRole.Separator);
        await FocusSeparatorAsync(host);
        await host.Page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "286");

        // The window goes before the save's moment is up. Its screen is kept by the server, so the save is still due.
        await host.StopAsync();
        var written = host.Logs.Entries.Count;

        var settings = host.Services.GetRequiredService<SettingsService>();
        await Assert.That(await settings.GetAsync(_width)).IsEqualTo(286);
        await Task.Delay(500);
        await Assert.That(host.Logs.Entries.Skip(written).Any(entry => entry.Contains("UPDATE") || entry.Contains("INSERT"))).IsFalse();
    }

    [Test]
    public async Task The_line_lights_up_when_pointed_at_or_focused_and_runs_the_full_height()
    {
        await using var host = await BrowserHost.StartAsync();
        await OpenAsync(host);
        var separator = host.Page.GetByRole(AriaRole.Separator);
        const string Background = "() => getComputedStyle(document.querySelector('[role=separator]'), '::after').backgroundColor";

        var rest = await host.Page.EvaluateAsync<string>(Background);
        await separator.HoverAsync();
        var pointed = await host.Page.EvaluateAsync<string>(Background);
        await host.Page.Mouse.MoveAsync(900, 400);
        await FocusSeparatorAsync(host);
        var focused = await host.Page.EvaluateAsync<string>(Background);

        await Assert.That(rest).IsEqualTo("rgba(0, 0, 0, 0)");
        await Assert.That(pointed).IsNotEqualTo(rest);
        await Assert.That(focused).IsEqualTo(pointed);
        var page = await host.Page.Locator(".page").BoundingBoxAsync();
        var line = await separator.BoundingBoxAsync();
        await Assert.That(line!.Height).IsEqualTo(page!.Height);
    }

    [Test]
    public async Task The_margins_content_scrolls_on_its_own_while_the_page_stays_put()
    {
        await using var host = await BrowserHost.StartAsync();
        await OpenAsync(host);

        await host.Page.Locator(".margin-scroll").EvaluateAsync("scroller => { scroller.scrollTop = 3000; }");

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Treeitem).First).Not.ToHaveTextAsync("Page 1");
        await Assert.That(await host.Page.EvaluateAsync<double>("() => scrollY")).IsEqualTo(0);
        await Assert.That(await host.Page.Locator(".margin-scroll").EvaluateAsync<double>("scroller => scroller.scrollTop")).IsGreaterThan(2000);
        await Assert.That(await host.Page.Locator(".margin-scroll").EvaluateAsync<string>("scroller => getComputedStyle(scroller).overflowY")).IsEqualTo("auto");
        await Assert.That(await ViolationsAsync(host)).IsEmpty();
    }

    [Test]
    public async Task The_tree_draws_only_the_rows_in_view_and_keys_reach_rows_that_are_not_drawn()
    {
        await using var host = await BrowserHost.StartAsync();
        await OpenAsync(host);
        var items = host.Page.GetByRole(AriaRole.Treeitem);
        await Assert.That(await items.CountAsync()).IsLessThan(150);
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Tree, new() { Name = "Pages" })).ToBeVisibleAsync();

        await host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Page 1", Exact = true }).FocusAsync();
        await host.Page.Keyboard.PressAsync("End");

        var last = host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Page 25.8.10", Exact = true });
        await Assertions.Expect(last).ToBeFocusedAsync();
        await Assertions.Expect(last).ToHaveAttributeAsync("aria-level", "3");
        await Assertions.Expect(last).ToHaveAttributeAsync("aria-posinset", "10");
        await Assertions.Expect(last).ToHaveAttributeAsync("aria-setsize", "10");
        await Assert.That(await items.CountAsync()).IsLessThan(150);

        await host.Page.Keyboard.PressAsync("Home");

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Page 1", Exact = true })).ToBeFocusedAsync();
        await Assert.That(await host.Page.EvaluateAsync<double>("() => scrollY")).IsEqualTo(0);
        await Assert.That(await ViolationsAsync(host)).IsEmpty();
    }

    [Test]
    public async Task The_arrow_keys_expand_collapse_and_move_to_the_child_and_parent_and_Enter_opens()
    {
        await using var host = await BrowserHost.StartAsync();
        await OpenAsync(host);
        var top = host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Page 1", Exact = true });
        var child = host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Page 1.1", Exact = true });
        await top.FocusAsync();
        await Assertions.Expect(top).ToHaveAttributeAsync("aria-expanded", "true");

        await host.Page.Keyboard.PressAsync("ArrowLeft");
        await Assertions.Expect(top).ToHaveAttributeAsync("aria-expanded", "false");
        await Assertions.Expect(child).ToHaveCountAsync(0);
        await host.Page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(top).ToHaveAttributeAsync("aria-expanded", "true");
        await host.Page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(child).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("ArrowDown");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Page 1.1.1", Exact = true })).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("ArrowLeft");
        await Assertions.Expect(child).ToBeFocusedAsync();

        // Nothing scrolled the page or the margin by itself.
        await Assert.That(await host.Page.EvaluateAsync<double>("() => scrollY")).IsEqualTo(0);

        await host.Page.Keyboard.PressAsync("Enter");

        await Assertions.Expect(host.Page.Locator("#open-title")).ToHaveTextAsync("Page 1.1");
        await Assertions.Expect(host.Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex($"open={MarginTreePage.IdOf("Page 1.1")}"));
        await Assert.That(await ViolationsAsync(host)).IsEmpty();
    }

    [Test]
    public async Task Which_items_are_collapsed_is_remembered_after_a_restart()
    {
        await using var host = await BrowserHost.StartAsync();
        await OpenAsync(host);
        var top = host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Page 1", Exact = true });
        await top.FocusAsync();
        await host.Page.Keyboard.PressAsync("ArrowLeft");
        await Assertions.Expect(top).ToHaveAttributeAsync("aria-expanded", "false");
        var settings = host.Services.GetRequiredService<SettingsService>();
        await WaitUntilAsync(async () => (await settings.GetAsync(new SettingKey<Guid[]>("tree.margin-test.collapsed", []))).Length == 1);

        await OpenAsync(host);

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Page 1", Exact = true })).ToHaveAttributeAsync("aria-expanded", "false");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Page 1.1", Exact = true })).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Treeitem, new() { Name = MarginTreePage.LongTitle, Exact = true })).ToHaveAttributeAsync("aria-expanded", "true");
    }

    [Test]
    public async Task A_long_title_ends_in_an_ellipsis_with_the_whole_title_in_a_tooltip_and_actions_show_on_hover_and_focus()
    {
        await using var host = await BrowserHost.StartAsync();
        // Opening it scrolls the tree to it, as far down as it is.
        await host.Page.GotoAsync($"{Address}?open={MarginTreePage.IdOf(MarginTreePage.LongTitle)}");
        await WaitUntilInteractiveAsync(host);
        var row = host.Page.GetByRole(AriaRole.Treeitem, new() { Name = MarginTreePage.LongTitle, Exact = true });
        var title = row.Locator(".title");

        await Assertions.Expect(title).ToHaveAttributeAsync("title", MarginTreePage.LongTitle);
        await Assert.That(await title.EvaluateAsync<string>("t => getComputedStyle(t).textOverflow")).IsEqualTo("ellipsis");
        await Assert.That(await title.EvaluateAsync<bool>("t => t.scrollWidth > t.clientWidth")).IsTrue();

        var actions = row.GetByRole(AriaRole.Button);
        await Assertions.Expect(actions).ToBeHiddenAsync();
        await row.HoverAsync();
        await Assertions.Expect(actions).ToBeVisibleAsync();
        await host.Page.Mouse.MoveAsync(900, 400);
        await Assertions.Expect(actions).ToBeHiddenAsync();
        await row.FocusAsync();
        await Assertions.Expect(actions).ToBeVisibleAsync();
        await Assertions.Expect(actions).ToHaveAttributeAsync("aria-label", $"New page in {MarginTreePage.LongTitle}");

        // Each level is 16 px further in.
        var topLeft = (await title.BoundingBoxAsync())!.X;
        var childLeft = (await host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Page 2.1", Exact = true }).Locator(".title").BoundingBoxAsync())!.X;
        var leafLeft = (await host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Page 2.1.1", Exact = true }).Locator(".title").BoundingBoxAsync())!.X;
        await Assert.That(childLeft - topLeft).IsEqualTo(16f).Within(0.5f);
        await Assert.That(leafLeft - childLeft).IsEqualTo(16f).Within(0.5f);
        await Assert.That(await ViolationsAsync(host)).IsEmpty();
    }

    [Test]
    public async Task Dots_on_the_line_mark_the_open_item_and_those_it_is_inside_and_stack_under_a_collapsed_one()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Page.GotoAsync($"{Address}?open={MarginTreePage.IdOf("Page 3.2.4")}");
        await WaitUntilInteractiveAsync(host);
        var line = await LineCentreAsync(host);

        var open = Dots(host, "Page 3.2.4");
        await Assertions.Expect(open).ToHaveCountAsync(1);
        await Assert.That((await open.BoundingBoxAsync())!.Width).IsEqualTo(12);
        await Assert.That(Centre(await open.BoundingBoxAsync())).IsEqualTo(line).Within(0.6);
        foreach (var inside in new[] { "Page 3.2", "Page 3" })
        {
            var dot = Dots(host, inside);
            await Assertions.Expect(dot).ToHaveCountAsync(1);
            await Assert.That((await dot.BoundingBoxAsync())!.Width).IsEqualTo(7);
            await Assert.That(Centre(await dot.BoundingBoxAsync())).IsEqualTo(line).Within(0.6);
        }

        await Assertions.Expect(Dots(host, "Page 3.1")).ToHaveCountAsync(0);

        // Collapsing the page the open one is in: its dot goes beneath the page's own, both on the line.
        await host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Page 3.2", Exact = true }).FocusAsync();
        await host.Page.Keyboard.PressAsync("ArrowLeft");

        var stacked = Dots(host, "Page 3.2");
        await Assertions.Expect(stacked).ToHaveCountAsync(2);
        var small = (await stacked.Nth(0).BoundingBoxAsync())!;
        var large = (await stacked.Nth(1).BoundingBoxAsync())!;
        await Assert.That(small.Width).IsEqualTo(7);
        await Assert.That(large.Width).IsEqualTo(12);
        await Assert.That(Centre(small)).IsEqualTo(line).Within(0.6);
        await Assert.That(Centre(large)).IsEqualTo(line).Within(0.6);
        await Assert.That(large.Y + large.Height / 2).IsGreaterThan(small.Y + small.Height / 2);
        await Assert.That(await host.Page.Locator(".dot.open").CountAsync()).IsEqualTo(1);
        await Assert.That(await ViolationsAsync(host)).IsEmpty();
    }

    [Test]
    public async Task Below_900_px_the_tree_is_a_drawer_opened_by_a_button_with_a_scrim_that_Escape_closes()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Page.SetViewportSizeAsync(640, 480);
        await OpenAsync(host, wait: false);
        var button = host.Page.GetByRole(AriaRole.Button, new() { Name = "Pages", Exact = true });
        var tree = host.Page.GetByRole(AriaRole.Tree, new() { Name = "Pages" });

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Separator)).ToBeHiddenAsync();
        await Assertions.Expect(tree).ToBeHiddenAsync();
        await Assertions.Expect(button).ToBeVisibleAsync();
        await Assertions.Expect(button).ToHaveAttributeAsync("aria-expanded", "false");

        await button.ClickAsync();

        await Assertions.Expect(tree).ToBeVisibleAsync();
        await Assertions.Expect(button).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(host.Page.Locator(".scrim")).ToBeVisibleAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Treeitem).First).ToBeFocusedAsync();
        await Assert.That(await host.Page.Locator(".dot").CountAsync()).IsEqualTo(0);

        await host.Page.Keyboard.PressAsync("Escape");

        await Assertions.Expect(tree).ToBeHiddenAsync();
        await Assertions.Expect(host.Page.Locator(".scrim")).ToBeHiddenAsync();
        await Assertions.Expect(button).ToBeFocusedAsync();

        // The scrim closes it too, and choosing a page goes to it and closes it.
        await button.ClickAsync();
        await Assertions.Expect(tree).ToBeVisibleAsync();
        await host.Page.Mouse.ClickAsync(620, 400);
        await Assertions.Expect(tree).ToBeHiddenAsync();

        await button.ClickAsync();
        await Assertions.Expect(tree).ToBeVisibleAsync();
        await host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Page 1.1", Exact = true }).ClickAsync();
        await Assertions.Expect(host.Page.Locator("#open-title")).ToHaveTextAsync("Page 1.1");
        await Assertions.Expect(tree).ToBeHiddenAsync();
        await Assert.That(await ViolationsAsync(host)).IsEmpty();
    }

    [Test]
    [Arguments(640, 480)]
    [Arguments(899, 600)]
    public async Task The_drawer_button_sits_below_the_windows_drag_strip_and_the_drawer_and_scrim_are_no_drag(int width, int height)
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Page.SetViewportSizeAsync(width, height);
        await OpenAsync(host, wait: false);
        var button = host.Page.GetByRole(AriaRole.Button, new() { Name = "Pages", Exact = true });
        var strip = await host.Page.EvaluateAsync<double>("() => parseFloat(getComputedStyle(document.documentElement).fontSize) * 2.25");

        await Assertions.Expect(button).ToBeVisibleAsync();
        await Assert.That((double)(await button.BoundingBoxAsync())!.Y).IsGreaterThanOrEqualTo(strip);

        await button.ClickAsync();
        await Assertions.Expect(host.Page.Locator(".scrim")).ToBeVisibleAsync();

        await Assert.That(await host.Page.Locator(".scrim").EvaluateAsync<string>("e => getComputedStyle(e).getPropertyValue('-webkit-app-region')")).IsEqualTo("no-drag");
        await Assert.That(await host.Page.Locator(".margin-panel").EvaluateAsync<string>("e => getComputedStyle(e).getPropertyValue('-webkit-app-region')")).IsEqualTo("no-drag");
    }

    [Test]
    public async Task The_separator_and_the_margin_do_not_take_part_in_dragging_the_window_except_where_they_are_not_the_line()
    {
        await using var host = await BrowserHost.StartAsync();
        await OpenAsync(host);

        await Assert.That(await host.Page.GetByRole(AriaRole.Separator).EvaluateAsync<string>("e => getComputedStyle(e).getPropertyValue('-webkit-app-region')")).IsEqualTo("no-drag");
        // The margin's list starts below the strip across the top, so there is nothing to click under it.
        var strip = await host.Page.EvaluateAsync<double>("() => parseFloat(getComputedStyle(document.documentElement).fontSize) * 2.25");
        await Assert.That((double)(await host.Page.Locator(".margin-scroll").BoundingBoxAsync())!.Y).IsGreaterThanOrEqualTo(strip);
        await Assert.That(await host.Page.Locator(".margin-panel").EvaluateAsync<string>("e => getComputedStyle(e).getPropertyValue('-webkit-app-region')")).IsNotEqualTo("no-drag");
    }

    [Test]
    public async Task Widening_the_window_closes_an_open_drawer_and_narrowing_it_again_does_not_reopen_it()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Page.SetViewportSizeAsync(640, 480);
        await OpenAsync(host, wait: false);
        var button = host.Page.GetByRole(AriaRole.Button, new() { Name = "Pages", Exact = true });
        var tree = host.Page.GetByRole(AriaRole.Tree, new() { Name = "Pages" });
        await button.ClickAsync();
        await Assertions.Expect(tree).ToBeVisibleAsync();

        await host.Page.SetViewportSizeAsync(1200, 800);
        await Assertions.Expect(host.Page.Locator(".page")).Not.ToHaveClassAsync(new System.Text.RegularExpressions.Regex("drawer-open"));
        await Assertions.Expect(tree).ToBeVisibleAsync();

        await host.Page.SetViewportSizeAsync(640, 480);

        await Assertions.Expect(tree).ToBeHiddenAsync();
        await Assertions.Expect(host.Page.Locator(".scrim")).ToHaveCountAsync(0);
        await Assertions.Expect(button).ToHaveAttributeAsync("aria-expanded", "false");
    }

    [Test]
    public async Task At_900_px_and_above_the_margin_holds_the_tree_beside_the_line()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Page.SetViewportSizeAsync(900, 600);
        await OpenAsync(host);

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Tree, new() { Name = "Pages" })).ToBeVisibleAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Separator)).ToBeVisibleAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Button, new() { Name = "Pages", Exact = true })).ToBeHiddenAsync();
    }

    [Test]
    public async Task A_task_view_keeps_the_fixed_margin()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.OpenAsync("/today");

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Separator)).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.Locator(".margin-panel")).ToHaveCountAsync(0);
        var line = await host.Page.Locator(".page").EvaluateAsync<string>("page => getComputedStyle(page, '::before').left");
        await Assert.That(line).IsEqualTo("148px");
    }

    // The list of rows draws style attributes for its spacers, which the policy blocks and a script sets again (0019).
    // Those are reported each time and aren't what these tests are about, but nothing else may be.
    private static async Task<IEnumerable<string>> ViolationsAsync(BrowserHost host) =>
        (await host.Violations.ListAsync()).Where(violation => !violation.StartsWith("style-src-attr inline", StringComparison.Ordinal));

    private static async Task OpenAsync(BrowserHost host, bool wait = true)
    {
        await host.OpenAsync(Address);
        if (wait)
        {
            await WaitUntilInteractiveAsync(host);
        }
    }

    // The script that resizes the margin is loaded after the page is interactive, and has set the width when it's ready.
    private static Task WaitUntilInteractiveAsync(BrowserHost host) =>
        host.Page.WaitForFunctionAsync("() => document.querySelector('.page').style.getPropertyValue('--margin-resized') !== ''");

    private static async Task FocusSeparatorAsync(BrowserHost host) => await host.Page.GetByRole(AriaRole.Separator).FocusAsync();

    private static async Task DragAsync(BrowserHost host, double by)
    {
        var box = (await host.Page.GetByRole(AriaRole.Separator).BoundingBoxAsync())!;
        var x = box.X + box.Width / 2;
        await host.Page.Mouse.MoveAsync((float)x, 300);
        await host.Page.Mouse.DownAsync();
        await host.Page.Mouse.MoveAsync((float)(x + by), 300, new MouseMoveOptions { Steps = 6 });
        await host.Page.Mouse.UpAsync();
    }

    private static async Task<double> PanelWidthAsync(BrowserHost host) =>
        (await host.Page.Locator(".margin-panel").BoundingBoxAsync())!.Width;

    private static async Task<double> LineCentreAsync(BrowserHost host)
    {
        var box = (await host.Page.GetByRole(AriaRole.Separator).BoundingBoxAsync())!;
        return box.X + box.Width / 2;
    }

    private static double Centre(LocatorBoundingBoxResult? box) => box!.X + box.Width / 2;

    private static ILocator Dots(BrowserHost host, string title) =>
        host.Page.Locator("li.item", new() { Has = host.Page.GetByRole(AriaRole.Treeitem, new() { Name = title, Exact = true }) }).Locator(".dot");

    private static async Task WaitForSettingAsync(BrowserHost host, int width)
    {
        var settings = host.Services.GetRequiredService<SettingsService>();
        await WaitUntilAsync(async () => await settings.GetAsync(_width) == width);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!await condition())
        {
            await Task.Delay(50, timeout.Token);
        }
    }
}
