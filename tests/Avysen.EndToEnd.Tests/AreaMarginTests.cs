using System.Text.RegularExpressions;
using Avysen.Core.Areas;
using Avysen.Core.Pages;
using Avysen.Core.Settings;
using Avysen.Core.Tasks;
using Avysen.Data.Export;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>An Area's margin (#197) in a real browser: adding, hiding, removing and opening the pages it holds.</summary>
public class AreaMarginTests
{
    [Test]
    public async Task Adding_a_page_brings_the_pages_inside_it_and_opening_one_keeps_the_margin()
    {
        await using var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        var pages = host.Services.GetRequiredService<PageService>();
        var renovation = await pages.CreateAsync("Home renovation");
        var bathroom = await pages.CreateAsync("Bathroom", renovation.Id);
        await pages.CreateAsync("Tile options", bathroom.Id);
        await pages.CreateAsync("Alarm codes");
        await host.OpenAsync($"/areas/{home.Id}");
        await Assertions.Expect(host.Page.GetByText("No pages yet.")).ToBeVisibleAsync();

        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Add pages to Home" }).ClickAsync();
        var dialog = host.Page.GetByRole(AriaRole.Dialog, new() { Name = "Add pages to Home" });
        await Assertions.Expect(dialog.GetByRole(AriaRole.Treeitem)).ToHaveCountAsync(4);

        // Bathroom alone brings itself and Tile options, not Home renovation.
        await dialog.GetByRole(AriaRole.Treeitem, new() { Name = "Bathroom", Exact = true }).ClickAsync();
        await Assertions.Expect(dialog.GetByRole(AriaRole.Treeitem, new() { Name = "Bathroom, Added" })).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(dialog.GetByRole(AriaRole.Treeitem, new() { Name = "Tile options, Included" })).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(dialog.GetByRole(AriaRole.Treeitem, new() { Name = "Home renovation", Exact = true })).ToHaveAttributeAsync("aria-selected", "false");

        // Find a page narrows the tree, and any page at any level can be chosen.
        await dialog.GetByRole(AriaRole.Searchbox, new() { Name = "Find a page" }).FillAsync("alarm");
        await Assertions.Expect(dialog.GetByRole(AriaRole.Treeitem)).ToHaveCountAsync(1);
        await dialog.GetByRole(AriaRole.Treeitem, new() { Name = "Alarm codes", Exact = true }).ClickAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Done" }).ClickAsync();
        await Assertions.Expect(dialog).ToHaveCountAsync(0);

        var margin = host.Page.Locator(".area-margin");
        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem)).ToHaveTextAsync(["Alarm codes", "Bathroom", "Tile options"]);

        // Opening a page shows it beside the margin, the Area first in its breadcrumb, and the margin stays.
        await host.Page.EvaluateAsync("() => { window.__margin = document.querySelector('.area-margin'); }");
        await margin.GetByRole(AriaRole.Treeitem, new() { Name = "Tile options", Exact = true }).ClickAsync();

        await Assertions.Expect(host.Page).ToHaveURLAsync(new Regex($"/areas/{home.Id}/pages/[^/]+$"));
        await Assertions.Expect(host.Page).ToHaveTitleAsync("Tile options · Avysen");
        await Assertions.Expect(host.Page.Locator(".breadcrumbs a")).ToHaveTextAsync(["Home", "Bathroom"]);
        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem, new() { Name = "Tile options", Exact = true })).ToHaveAttributeAsync("aria-selected", "true");
        await Assert.That(await host.Page.EvaluateAsync<bool>("() => window.__margin === document.querySelector('.area-margin')")).IsTrue();

        // Open tasks takes the screen back.
        await margin.GetByRole(AriaRole.Link, new() { Name = "Open tasks" }).ClickAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Heading, new() { Name = "Home", Level = 1 })).ToBeVisibleAsync();
        await Assert.That(await host.Page.EvaluateAsync<bool>("() => window.__margin === document.querySelector('.area-margin')")).IsTrue();
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Moving_to_an_Area_before_the_Pages_tree_s_script_has_loaded_leaves_the_window_working()
    {
        await using var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        await host.Services.GetRequiredService<PageService>().CreateAsync("Garden");

        // The tree's script arrives only once the Pages tree has gone, so it is asked to watch a tree that isn't there.
        var held = new TaskCompletionSource();
        await host.Context.RouteAsync("**/MarginTree.*", async route =>
        {
            await held.Task;
            await route.ContinueAsync();
        });
        await host.OpenAsync("/pages");
        await host.Page.Locator(".sidebar").GetByRole(AriaRole.Link, new() { Name = "Home", Exact = true }).ClickAsync();
        await Assertions.Expect(host.Page).ToHaveURLAsync(new Regex($"/areas/{home.Id}$"));
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Tree, new() { Name = "Pages", Exact = true })).ToHaveCountAsync(0);
        held.SetResult();

        var separator = host.Page.GetByRole(AriaRole.Separator);
        var before = int.Parse((await separator.GetAttributeAsync("aria-valuenow"))!, System.Globalization.CultureInfo.InvariantCulture);
        await separator.FocusAsync();
        await host.Page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", (before + 16).ToString(System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(host.Logs.Entries.Where(entry => entry.Contains("Unhandled exception", StringComparison.Ordinal))).IsEmpty();
    }

    [Test]
    public async Task Moving_between_Pages_and_an_Area_shows_and_saves_each_ones_own_margin_width()
    {
        await using var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        var settings = host.Services.GetRequiredService<SettingsService>();
        await settings.SetAsync(new SettingKey<int>("margin.pages.width", 0), 334);
        await settings.SetAsync(new SettingKey<int>("margin.area.width", 0), 350);
        await host.OpenAsync("/pages");
        var separator = host.Page.GetByRole(AriaRole.Separator);
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "334");

        // Moving in the window, without a new page load, shows the Area's own width.
        await host.Page.EvaluateAsync("() => { window.__loaded = true; }");
        await host.Page.Locator(".sidebar").GetByRole(AriaRole.Link, new() { Name = "Home", Exact = true }).ClickAsync();
        await Assertions.Expect(host.Page).ToHaveURLAsync(new Regex($"/areas/{home.Id}$"));
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "350");
        await Assert.That(await host.Page.EvaluateAsync<bool>("() => window.__loaded === true")).IsTrue();
        // The width is drawn in rem, so it grows with the text: 350 px at the default text size.
        await Assertions.Expect(host.Page.Locator(".page")).ToHaveCSSAsync("--margin-resized", "21.875rem");

        // A resize there saves the Area's width and leaves Pages' alone.
        await separator.FocusAsync();
        await host.Page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "366");
        await WaitUntilAsync(async () => await settings.GetAsync(new SettingKey<int>("margin.area.width", 0)) == 366);
        await Assert.That(await settings.GetAsync(new SettingKey<int>("margin.pages.width", 0))).IsEqualTo(334);

        // Going back shows Pages' width.
        await host.Page.Locator(".sidebar").GetByRole(AriaRole.Link, new() { Name = "Pages", Exact = true }).ClickAsync();
        await Assertions.Expect(host.Page).ToHaveURLAsync(new Regex("/pages$"));
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "334");
        await Assert.That(await host.Page.EvaluateAsync<bool>("() => window.__loaded === true")).IsTrue();
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task A_resize_still_waiting_to_be_saved_when_moving_to_an_Area_is_saved_for_Pages()
    {
        await using var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        var settings = host.Services.GetRequiredService<SettingsService>();
        await settings.SetAsync(new SettingKey<int>("margin.pages.width", 0), 334);
        await settings.SetAsync(new SettingKey<int>("margin.area.width", 0), 350);
        await host.OpenAsync("/pages");
        var separator = host.Page.GetByRole(AriaRole.Separator);
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "334");
        await separator.FocusAsync();

        // Pages' width changes and the screen moves on, all before the moment for saving is up.
        await host.Page.Keyboard.PressAsync("ArrowLeft");
        await host.Page.Locator(".sidebar").GetByRole(AriaRole.Link, new() { Name = "Home", Exact = true }).ClickAsync();
        await Assertions.Expect(host.Page).ToHaveURLAsync(new Regex($"/areas/{home.Id}$"));
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "350");

        await WaitUntilAsync(async () => await settings.GetAsync(new SettingKey<int>("margin.pages.width", 0)) == 318);
        await Task.Delay(500);
        await Assert.That(await settings.GetAsync(new SettingKey<int>("margin.area.width", 0))).IsEqualTo(350);
        await Assertions.Expect(separator).ToHaveAttributeAsync("aria-valuenow", "350");
    }

    [Test]
    public async Task Typing_quickly_in_the_Add_pages_field_loses_no_key_and_keeps_the_order()
    {
        await using var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        var pages = host.Services.GetRequiredService<PageService>();
        const string Typed = "planting plan for the vegetable patch behind the shed";
        await pages.CreateAsync(Typed);
        await pages.CreateAsync("Alarm codes");
        await host.OpenAsync($"/areas/{home.Id}");
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Add pages to Home" }).ClickAsync();
        var dialog = host.Page.GetByRole(AriaRole.Dialog, new() { Name = "Add pages to Home" });
        await Assertions.Expect(dialog.GetByRole(AriaRole.Treeitem)).ToHaveCountAsync(2);
        var find = dialog.GetByRole(AriaRole.Searchbox, new() { Name = "Find a page" });

        // Every key as fast as the browser sends them, each answered by the page after the next has been typed.
        await find.PressSequentiallyAsync(Typed, new() { Delay = 0 });

        await Assertions.Expect(find).ToHaveValueAsync(Typed);
        await Assertions.Expect(dialog.GetByRole(AriaRole.Treeitem)).ToHaveTextAsync([Typed]);
        await Task.Delay(300);
        await Assertions.Expect(find).ToHaveValueAsync(Typed);
    }

    [Test]
    public async Task Hiding_a_page_leaves_it_out_until_the_eye_shows_it_and_Show_brings_it_back()
    {
        await using var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        var pages = host.Services.GetRequiredService<PageService>();
        var renovation = await pages.CreateAsync("Home renovation");
        var bathroom = await pages.CreateAsync("Bathroom", renovation.Id);
        await pages.CreateAsync("Tile options", bathroom.Id);
        await pages.AddToAreaAsync(renovation, home.Id);
        await host.OpenAsync($"/areas/{home.Id}");
        var margin = host.Page.Locator(".area-margin");
        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem)).ToHaveCountAsync(3);
        await Assertions.Expect(margin.GetByRole(AriaRole.Button, new() { Name = "Show hidden pages" })).ToHaveCountAsync(0);

        await OpenMenuAsync(margin, "Bathroom");
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Hide in Home" }).ClickAsync();

        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem)).ToHaveTextAsync(["Home renovation"]);
        var eye = margin.GetByRole(AriaRole.Button, new() { Name = "Show hidden pages" });
        await Assertions.Expect(eye).ToHaveAttributeAsync("aria-pressed", "false");

        await eye.ClickAsync();

        await Assertions.Expect(eye).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem)).ToHaveTextAsync(["Home renovation", "Bathroom", "Tile options"]);
        await Assertions.Expect(margin.Locator(".title.italic.muted")).ToHaveTextAsync(["Bathroom", "Tile options"]);

        await OpenMenuAsync(margin, "Bathroom");
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Show in Home" }).ClickAsync();

        await Assertions.Expect(margin.Locator(".title.italic")).ToHaveCountAsync(0);
        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem)).ToHaveCountAsync(3);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Removing_an_added_page_takes_it_and_the_pages_it_brought_out_of_the_area()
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

        await OpenMenuAsync(margin, "Home renovation");
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Remove from Home" }).ClickAsync();

        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem)).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.GetByText("No pages yet.")).ToBeVisibleAsync();
        // The pages themselves are untouched.
        await Assert.That((await pages.GetTreeAsync()).Single().Children.Single().Page.Title).IsEqualTo("Bathroom");
    }

    [Test]
    public async Task The_open_tasks_show_each_tasks_date_at_the_end_of_its_row_and_the_margin_counts_them()
    {
        await using var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        await host.Services.GetRequiredService<AreaService>().CreateAsync("Garden", home.Id);
        var tasks = host.Services.GetRequiredService<TaskService>();
        var task = await tasks.CreateAsync("Mow the lawn", home.Id);
        await tasks.RescheduleAsync(task, DateOnly.FromDateTime(DateTime.Now));
        await tasks.CreateAsync("Fix the gate", home.Id);
        await host.OpenAsync($"/areas/{home.Id}");

        await Assertions.Expect(host.Page.Locator(".area-margin .open-tasks .count")).ToHaveTextAsync("2 open");
        var row = host.Page.Locator(".task-row", new() { HasTextString = "Mow the lawn" });
        await Assertions.Expect(row.Locator(".due")).ToHaveTextAsync("Today");
        var title = await row.Locator(".title").BoundingBoxAsync();
        var due = await row.Locator(".due").BoundingBoxAsync();
        var rowBox = await row.BoundingBoxAsync();
        await Assert.That(due!.X).IsGreaterThan(title!.X + title.Width - 1);
        await Assert.That(due.X + due.Width).IsGreaterThan(rowBox!.X + rowBox.Width - 80);
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Heading, new() { Name = "Sub-areas" })).ToBeVisibleAsync();
    }

    [Test]
    public async Task The_areas_menu_opens_over_the_title_beside_it_and_settings_can_be_chosen()
    {
        await using var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        await host.OpenAsync($"/areas/{home.Id}");

        await host.Page.Locator(".area-margin").GetByRole(AriaRole.Button, new() { Name = "Actions for Home" }).ClickAsync();
        // The menu reaches over the page's title, and still takes the click.
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Settings…" }).ClickAsync();

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Dialog, new() { Name = "Home settings" })).ToBeVisibleAsync();
    }

    [Test]
    public async Task At_640_by_480_the_margin_is_a_drawer_and_choosing_a_page_closes_it()
    {
        await using var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        var pages = host.Services.GetRequiredService<PageService>();
        var plan = await pages.CreateAsync("Garden plan");
        await pages.AddToAreaAsync(plan, home.Id);
        await host.Page.SetViewportSizeAsync(640, 480);
        await host.OpenAsync($"/areas/{home.Id}");

        var toggle = host.Page.GetByRole(AriaRole.Button, new() { Name = "Home", Exact = true });
        await toggle.ClickAsync();
        await host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Garden plan", Exact = true }).ClickAsync();

        await Assertions.Expect(host.Page).ToHaveTitleAsync("Garden plan · Avysen");
        await Assertions.Expect(toggle).ToHaveAttributeAsync("aria-expanded", "false");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    // A page made from the margin and then changed in the page (#221): the margin must show and act on what is saved now.
    private static async Task<BrowserHost> StartWithNewPageAsync()
    {
        var host = await BrowserHost.StartAsync();
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        var pages = host.Services.GetRequiredService<PageService>();
        var renovation = await pages.CreateAsync("Home renovation");
        await pages.AddToAreaAsync(renovation, home.Id);
        await host.OpenAsync($"/areas/{home.Id}");
        var margin = host.Page.Locator(".area-margin");
        await OpenMenuAsync(margin, "Home renovation");
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "New page inside" }).ClickAsync();
        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem, new() { Name = "Untitled", Exact = true })).ToBeVisibleAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Title", Exact = true })).ToBeFocusedAsync();
        return host;
    }

    [Test]
    public async Task A_page_renamed_in_its_page_shows_the_new_title_in_the_margin_and_can_be_deleted_from_its_row()
    {
        await using var host = await StartWithNewPageAsync();
        var margin = host.Page.Locator(".area-margin");
        await host.Page.Keyboard.TypeAsync("Weekly sync");
        await host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" }).ClickAsync();

        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem)).ToHaveTextAsync(["Home renovation", "Weekly sync"]);
        await OpenMenuAsync(margin, "Weekly sync");
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Delete" }).ClickAsync();

        await Assertions.Expect(host.Page.Locator(".toast")).ToContainTextAsync("“Weekly sync” moved to the trash");
        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem)).ToHaveTextAsync(["Home renovation"]);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task A_page_renamed_in_its_page_is_exported_from_its_row_with_the_new_title()
    {
        await using var host = await StartWithNewPageAsync();
        var margin = host.Page.Locator(".area-margin");
        await host.Page.Keyboard.TypeAsync("Weekly sync");
        await host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" }).ClickAsync();
        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem, new() { Name = "Weekly sync", Exact = true })).ToBeVisibleAsync();

        await OpenMenuAsync(margin, "Weekly sync");
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Export to Markdown…" }).ClickAsync();

        var path = Path.Combine(host.DataDirectory, ExportStore.FolderName, "Weekly sync.md");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Status).Filter(new() { HasText = $"Exported to {path}" })).ToBeVisibleAsync();
        await Assert.That(await File.ReadAllTextAsync(path)).StartsWith("# Weekly sync");
    }

    [Test]
    public async Task A_page_whose_width_was_changed_or_that_started_from_a_template_can_be_archived_from_its_row()
    {
        await using var host = await StartWithNewPageAsync();
        var margin = host.Page.Locator(".area-margin");
        await host.Page.Keyboard.TypeAsync("Weekly sync");
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Page width: Readable. Change it" }).ClickAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Button, new() { Name = "Page width: Wide. Change it" })).ToBeVisibleAsync();
        await host.Page.Locator(".template-choices").GetByRole(AriaRole.Button, new() { Name = "Meeting" }).ClickAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" }).Locator("h3").First).ToHaveTextAsync("Who's there");

        await OpenMenuAsync(margin, "Weekly sync");
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Archive" }).ClickAsync();

        await Assertions.Expect(host.Page.Locator(".toast")).ToContainTextAsync("“Weekly sync” archived");
        await Assertions.Expect(host.Page.Locator(".toast")).Not.ToContainTextAsync("changed somewhere else");
        await Assertions.Expect(margin.GetByRole(AriaRole.Treeitem)).ToHaveTextAsync(["Home renovation"]);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    // The buttons at the end of a row show while it is pointed at.
    private static async Task OpenMenuAsync(ILocator margin, string title)
    {
        await margin.GetByRole(AriaRole.Treeitem, new() { Name = title, Exact = true }).HoverAsync();
        await margin.GetByRole(AriaRole.Button, new() { Name = $"Actions for {title}" }).ClickAsync();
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
