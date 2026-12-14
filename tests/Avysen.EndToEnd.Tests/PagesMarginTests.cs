using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>The page tree in the margin of Pages (#193) in a real browser: opening, finding, moving and deleting pages.</summary>
public class PagesMarginTests
{
    [Test]
    public async Task Opening_pages_from_the_tree_keeps_the_tree_and_how_far_it_was_scrolled()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        for (var number = 1; number <= 80; number++)
        {
            await pages.CreateAsync($"Page {number:D2}");
        }

        await host.OpenAsync("/pages");
        var tree = host.Page.Locator(".pages-margin > .tree");
        await Assertions.Expect(Row(host, "Page 01")).ToBeVisibleAsync();
        await tree.EvaluateAsync("scroller => { scroller.scrollTop = 800; window.__treeMarker = scroller; }");
        await Assertions.Expect(Row(host, "Page 30")).ToBeVisibleAsync();

        await Row(host, "Page 30").ClickAsync();
        await Assertions.Expect(host.Page).ToHaveTitleAsync("Page 30 · Avysen");
        await Assertions.Expect(Row(host, "Page 30")).ToHaveAttributeAsync("aria-selected", "true");
        await Row(host, "Page 32").ClickAsync();

        await Assertions.Expect(host.Page).ToHaveTitleAsync("Page 32 · Avysen");
        await Assertions.Expect(Row(host, "Page 32")).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(Row(host, "Page 30")).ToHaveAttributeAsync("aria-selected", "false");
        // The same element, scrolled as it was.
        await Assert.That(await host.Page.EvaluateAsync<bool>("() => window.__treeMarker === document.querySelector('.pages-margin > .tree')")).IsTrue();
        await Assert.That(await tree.EvaluateAsync<double>("scroller => scroller.scrollTop")).IsGreaterThan(700);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task With_no_page_open_Pages_lists_the_pages_edited_lately_and_opens_one()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var garden = await pages.CreateAsync("Garden");
        await pages.CreateAsync("Planting plan", garden.Id);

        await host.OpenAsync("/pages");

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Heading, new() { Name = "Pages", Level = 1 })).ToBeVisibleAsync();
        await Assertions.Expect(host.Page.Locator(".recent li a")).ToHaveTextAsync(["Planting plan", "Garden"]);
        await Assertions.Expect(host.Page.GetByText("Add a page")).ToHaveCountAsync(0);

        await host.Page.Locator(".recent a", new() { HasTextString = "Planting plan" }).ClickAsync();

        await Assertions.Expect(host.Page).ToHaveTitleAsync("Planting plan · Avysen");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Link, new() { Name = "Garden" }).First).ToBeVisibleAsync();
    }

    [Test]
    public async Task Finding_a_page_shows_the_matches_and_what_they_are_inside()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var garden = await pages.CreateAsync("Garden");
        var plan = await pages.CreateAsync("Planting plan", garden.Id);
        await pages.CreateAsync("Seeds", plan.Id);
        await pages.CreateAsync("Alarm codes");
        await host.OpenAsync("/pages");
        await Assertions.Expect(Rows(host)).ToHaveCountAsync(4);

        await host.Page.GetByRole(AriaRole.Searchbox, new() { Name = "Find a page" }).FillAsync("seed");

        await Assertions.Expect(Rows(host)).ToHaveTextAsync(["Garden", "Planting plan", "Seeds"]);

        await host.Page.GetByRole(AriaRole.Searchbox, new() { Name = "Find a page" }).FillAsync("nothing like it");
        await Assertions.Expect(host.Page.GetByText("No pages match.")).ToBeVisibleAsync();

        await host.Page.GetByRole(AriaRole.Searchbox, new() { Name = "Find a page" }).FillAsync("");

        await Assertions.Expect(Rows(host)).ToHaveCountAsync(4);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Typing_quickly_in_a_find_field_loses_no_key_and_keeps_the_order()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        const string Typed = "planting plan for the vegetable patch behind the shed";
        await pages.CreateAsync(Typed);
        await pages.CreateAsync("Alarm codes");
        await host.OpenAsync("/pages");
        await Assertions.Expect(Rows(host)).ToHaveCountAsync(2);
        var find = host.Page.GetByRole(AriaRole.Searchbox, new() { Name = "Find a page" });

        // Every key as fast as the browser sends them, each answered by the page after the next has been typed.
        await find.PressSequentiallyAsync(Typed, new() { Delay = 0 });

        await Assertions.Expect(find).ToHaveValueAsync(Typed);
        await Assertions.Expect(Rows(host)).ToHaveTextAsync([Typed]);
        await Task.Delay(300);
        await Assertions.Expect(find).ToHaveValueAsync(Typed);

        // Clearing with Escape still empties it, and typing carries on in the new field.
        await host.Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(find).ToHaveValueAsync("");
        await Assertions.Expect(Rows(host)).ToHaveCountAsync(2);
        await Assertions.Expect(find).ToBeFocusedAsync();
        await host.Page.Keyboard.TypeAsync("alarm");
        await Assertions.Expect(find).ToHaveValueAsync("alarm");
        await Assertions.Expect(Rows(host)).ToHaveTextAsync(["Alarm codes"]);
    }

    [Test]
    public async Task Plus_makes_an_untitled_page_and_a_rows_plus_makes_one_inside_it()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var garden = await pages.CreateAsync("Garden");
        await host.OpenAsync("/pages");

        await host.Page.GetByRole(AriaRole.Button, new() { Name = "New page", Exact = true }).ClickAsync();

        await Assertions.Expect(host.Page).ToHaveTitleAsync("Untitled · Avysen");
        await Assertions.Expect(Row(host, "Untitled")).ToHaveAttributeAsync("aria-selected", "true");

        await Row(host, "Garden").HoverAsync();
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "New page inside Garden" }).ClickAsync();

        await Assertions.Expect(Row(host, "Untitled")).ToHaveCountAsync(2);
        // Both pages are titled "Untitled", so the new one inside Garden is found by its ID.
        var tree = await pages.GetTreeAsync();
        var inside = tree.Single(node => node.Page.Id == garden.Id).Children.Single().Page;
        await Assert.That(inside.Title).IsEqualTo("Untitled");
        await Assertions.Expect(host.Page.Locator($"[role=treeitem][data-id='{inside.Id}']")).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(host.Page.Locator("[role=treeitem][aria-selected=true]")).ToHaveCountAsync(1);
    }

    [Test]
    public async Task Dragging_a_page_onto_another_moves_it_inside_and_back_to_the_top_level()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var garden = await pages.CreateAsync("Garden");
        var plan = await pages.CreateAsync("Planting plan");
        await host.OpenAsync("/pages");
        await Assertions.Expect(Rows(host)).ToHaveCountAsync(2);

        // Each step is made when the page has answered the last, so that the drop doesn't come before the drag was heard.
        await Row(host, "Planting plan").HoverAsync();
        await host.Page.Mouse.DownAsync();
        await host.Page.Mouse.MoveAsync(0, 0, new MouseMoveOptions { Steps = 5 });
        await Row(host, "Garden").HoverAsync();
        await Assertions.Expect(Row(host, "Garden")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("over"));
        await host.Page.Mouse.UpAsync();

        await Assertions.Expect(Row(host, "Planting plan")).ToHaveAttributeAsync("aria-level", "2");
        await Assert.That((await pages.FindAsync(plan.Id))!.ParentId).IsEqualTo(garden.Id);

        // The top-level line shows only once a drag has begun, so this drag is made step by step. The row under the
        // pointer is outlined in the accent while it is over a page it could go inside.
        await Row(host, "Planting plan").HoverAsync();
        await host.Page.Mouse.DownAsync();
        await host.Page.Mouse.MoveAsync(0, 0, new MouseMoveOptions { Steps = 5 });
        await Assertions.Expect(host.Page.Locator(".drop-top")).ToBeVisibleAsync();
        await host.Page.Locator(".drop-top").HoverAsync();
        await Assertions.Expect(host.Page.Locator(".drop-top.over")).ToBeVisibleAsync();
        await host.Page.Mouse.UpAsync();

        await Assertions.Expect(Row(host, "Planting plan")).ToHaveAttributeAsync("aria-level", "1");
        await Assert.That((await pages.FindAsync(plan.Id))!.ParentId).IsNull();
        await Assertions.Expect(host.Page.Locator(".drop-top")).ToHaveCountAsync(0);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task The_row_under_a_dragged_page_is_outlined_with_a_dashed_accent_line()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        await pages.CreateAsync("Garden");
        await pages.CreateAsync("Planting plan");
        await host.OpenAsync("/pages");

        await Row(host, "Planting plan").HoverAsync();
        await host.Page.Mouse.DownAsync();
        await Row(host, "Garden").HoverAsync(new() { Position = new Position { X = 40, Y = 10 } });
        await host.Page.Mouse.MoveAsync(60, 140, new MouseMoveOptions { Steps = 5 });
        await Row(host, "Garden").HoverAsync();

        await Assertions.Expect(Row(host, "Garden")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("over"));
        var outline = await Row(host, "Garden").EvaluateAsync<string>("row => getComputedStyle(row).outlineStyle");
        await Assert.That(outline).IsEqualTo("dashed");
        await host.Page.Mouse.UpAsync();
    }

    [Test]
    public async Task Move_to_finds_a_page_and_moves_the_page_inside_it_by_keyboard()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var garden = await pages.CreateAsync("Garden");
        await pages.CreateAsync("Greenhouse");
        var shed = await pages.CreateAsync("Shed");
        await host.OpenAsync("/pages");

        await Row(host, "Shed").HoverAsync();
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Actions for Shed" }).ClickAsync();
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Move to…" }).ClickAsync();

        var dialog = host.Page.GetByRole(AriaRole.Dialog, new() { Name = "Move “Shed” to…" });
        await Assertions.Expect(dialog).ToBeVisibleAsync();
        await Assertions.Expect(dialog.GetByRole(AriaRole.Textbox, new() { Name = "Find a page" })).ToBeFocusedAsync();
        await host.Page.Keyboard.TypeAsync("garden");
        await Assertions.Expect(dialog.Locator(".target")).ToHaveTextAsync(["Garden"]);
        await host.Page.Keyboard.PressAsync("Enter");

        await Assertions.Expect(dialog).ToHaveCountAsync(0);
        await Assertions.Expect(Row(host, "Shed")).ToHaveAttributeAsync("aria-level", "2");
        await Assert.That((await pages.FindAsync(shed.Id))!.ParentId).IsEqualTo(garden.Id);
        // Focus is back on the page's row, which is where its buttons are reached from.
        await Assertions.Expect(Row(host, "Shed")).ToBeFocusedAsync();
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task A_rows_menu_is_as_tall_as_its_items()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        await pages.CreateAsync("Garden");
        await host.OpenAsync("/pages");

        await Row(host, "Garden").HoverAsync();
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Actions for Garden" }).ClickAsync();

        var menu = host.Page.GetByRole(AriaRole.Menu);
        await Assertions.Expect(menu).ToBeVisibleAsync();
        var list = await menu.BoundingBoxAsync();
        var last = await menu.GetByRole(AriaRole.Menuitem).Last.BoundingBoxAsync();
        // The list's own padding and border only: it isn't stretched down the window.
        await Assert.That(list!.Y + list.Height - (last!.Y + last.Height)).IsLessThan(16);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Move_to_does_not_offer_the_page_or_those_inside_it_and_escape_closes_it_without_a_move()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var garden = await pages.CreateAsync("Garden");
        await pages.CreateAsync("Planting plan", garden.Id);
        await pages.CreateAsync("Work");
        await host.OpenAsync("/pages");

        await Row(host, "Garden").HoverAsync();
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Actions for Garden" }).ClickAsync();
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Move to…" }).ClickAsync();

        var dialog = host.Page.GetByRole(AriaRole.Dialog);
        await Assertions.Expect(dialog.Locator(".target")).ToHaveTextAsync(["Work"]);
        // Escape is heard once focus is in the dialog, which comes after it is drawn: a key sent before is lost.
        await Assertions.Expect(dialog.GetByRole(AriaRole.Textbox, new() { Name = "Find a page" })).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Escape");

        await Assertions.Expect(dialog).ToHaveCountAsync(0);
        await Assert.That((await pages.FindAsync(garden.Id))!.ParentId).IsNull();
    }

    [Test]
    public async Task Delete_moves_a_page_and_those_inside_it_to_the_trash_at_once_and_undo_brings_them_back()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var garden = await pages.CreateAsync("Garden");
        await pages.CreateAsync("Planting plan", garden.Id);
        await pages.CreateAsync("Work");
        await host.OpenAsync($"/pages/{garden.Id}");
        await Assertions.Expect(Rows(host)).ToHaveCountAsync(3);

        await Row(host, "Garden").HoverAsync();
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Actions for Garden" }).ClickAsync();
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Delete" }).ClickAsync();

        // No confirmation: the page is gone, Pages is open and the toast offers Undo.
        await Assertions.Expect(Rows(host)).ToHaveTextAsync(["Work"]);
        await Assertions.Expect(host.Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/pages$"));
        var toast = host.Page.Locator(".toast");
        await Assertions.Expect(toast).ToContainTextAsync("“Garden” and the 1 page inside it moved to the trash");
        await Assert.That(await pages.GetTreeAsync()).Count().IsEqualTo(1);

        await toast.GetByRole(AriaRole.Button, new() { Name = "Undo" }).ClickAsync();

        await Assertions.Expect(Rows(host)).ToHaveTextAsync(["Garden", "Planting plan", "Work"]);
        await Assert.That(PageService.Flatten(await pages.GetTreeAsync()).Count()).IsEqualTo(3);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Archive_hides_a_page_with_its_own_toast_and_a_row_menu_is_reached_by_keyboard()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        await pages.CreateAsync("Garden");
        await host.OpenAsync("/pages");

        await Row(host, "Garden").FocusAsync();
        await host.Page.Keyboard.PressAsync("Tab");
        await host.Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Button, new() { Name = "Actions for Garden" })).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Enter");
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Archive" }).ClickAsync();

        await Assertions.Expect(Rows(host)).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.Locator(".toast")).ToContainTextAsync("“Garden” archived");
        await Assert.That(await pages.GetTreeAsync()).IsEmpty();
    }

    [Test]
    public async Task At_640_by_480_the_tree_is_in_a_drawer_that_opens_a_page_and_closes()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Page.SetViewportSizeAsync(640, 480);
        var pages = host.Services.GetRequiredService<PageService>();
        await pages.CreateAsync("Garden");
        await host.OpenAsync("/pages");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Tree, new() { Name = "Pages" })).ToBeHiddenAsync();

        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Pages", Exact = true }).ClickAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Tree, new() { Name = "Pages" })).ToBeVisibleAsync();
        await Row(host, "Garden").ClickAsync();

        await Assertions.Expect(host.Page).ToHaveTitleAsync("Garden · Avysen");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Tree, new() { Name = "Pages" })).ToBeHiddenAsync();
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    private static ILocator Rows(BrowserHost host) => host.Page.GetByRole(AriaRole.Treeitem);

    private static ILocator Row(BrowserHost host, string title) => host.Page.GetByRole(AriaRole.Treeitem, new() { Name = title, Exact = true });
}
