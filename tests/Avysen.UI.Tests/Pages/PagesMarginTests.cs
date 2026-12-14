using Avysen.Core.Pages;
using Avysen.UI.Components;
using Avysen.UI.Layout;
using Avysen.UI.Pages;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Assertions.Enums;

namespace Avysen.UI.Tests.Pages;

/// <summary>The page tree in the margin of Pages (#193): finding, making, moving, archiving and deleting pages from its rows.</summary>
public class PagesMarginTests
{
    [Test]
    public async Task Pages_shows_the_tree_in_the_margin_in_title_order_with_the_open_page_marked()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        await context.Pages.CreateAsync("Alarm codes");

        var screen = Render(context, plan.Id);

        await Assert.That(screen.Find(".page").ClassList).Contains("resizable");
        await Assert.That(screen.Find(".pages-margin h2").TextContent).IsEqualTo("Pages");
        await Assert.That(Titles(screen)).IsEquivalentTo(["Alarm codes", "Garden", "Planting plan"], CollectionOrdering.Matching);
        await Assert.That(Row(screen, "Planting plan").GetAttribute("aria-level")).IsEqualTo("2");
        await Assert.That(Row(screen, "Planting plan").GetAttribute("aria-selected")).IsEqualTo("true");
        await Assert.That(Row(screen, "Garden").GetAttribute("aria-selected")).IsEqualTo("false");
        await Assert.That(screen.Find(".drawer-toggle").TextContent.Trim()).IsEqualTo("Pages");
    }

    [Test]
    public async Task Choosing_a_row_opens_that_page()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var screen = Render(context);

        Row(screen, "Garden").Click();

        await Assert.That(context.CurrentUri).EndsWith($"/pages/{garden.Id}");
    }

    [Test]
    public async Task Opening_one_page_from_another_keeps_the_tree_where_it_is()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var shed = await context.Pages.CreateAsync("Shed");
        var view = context.Render<PageView>(parameters => parameters.Add(p => p.Id, garden.Id));
        var before = view.FindComponent<MarginTree>().Instance;
        await Assert.That(Row(view, "Shed").GetAttribute("aria-selected")).IsEqualTo("false");

        view.Render(parameters => parameters.Add(p => p.Id, shed.Id));

        // The same tree, not one drawn anew, so how far it was scrolled stays.
        await Assert.That(ReferenceEquals(view.FindComponent<MarginTree>().Instance, before)).IsTrue();
        await Assert.That(Row(view, "Shed").GetAttribute("aria-selected")).IsEqualTo("true");
        await Assert.That(Row(view, "Garden").GetAttribute("aria-selected")).IsEqualTo("false");
        await Assert.That(view.Find("h1").TextContent.Trim()).IsEqualTo("Shed");
    }

    [Test]
    public async Task Opening_one_page_from_another_does_not_read_the_tree_or_build_its_items_again()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var shed = await context.Pages.CreateAsync("Shed");
        var view = context.Render<PageView>(parameters => parameters.Add(p => p.Id, garden.Id));
        var tree = view.FindComponent<PagesMargin>().Instance.Tree;
        var items = view.FindComponent<MarginTree>().Instance.Items;
        var lists = context.PageStore.Lists;

        view.Render(parameters => parameters.Add(p => p.Id, shed.Id));

        await Assert.That(view.Find("h1").TextContent.Trim()).IsEqualTo("Shed");
        await Assert.That(context.PageStore.Lists).IsEqualTo(lists);
        await Assert.That(ReferenceEquals(view.FindComponent<PagesMargin>().Instance.Tree, tree)).IsTrue();
        await Assert.That(ReferenceEquals(view.FindComponent<MarginTree>().Instance.Items, items)).IsTrue();
        await Assert.That(Row(view, "Shed").GetAttribute("aria-selected")).IsEqualTo("true");
    }

    [Test]
    public async Task Renaming_the_open_page_changes_its_row_in_the_tree()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        await context.Pages.CreateAsync("Shed");
        var view = context.Render<PageView>(parameters => parameters.Add(p => p.Id, garden.Id));

        view.Find("#page-title").Change("Allotment");

        view.WaitForState(() => Titles(view).Contains("Allotment"));
        await Assert.That(Titles(view)).IsEquivalentTo(["Allotment", "Shed"], CollectionOrdering.Matching);
        await Assert.That(Row(view, "Allotment").GetAttribute("aria-selected")).IsEqualTo("true");
    }

    [Test]
    public async Task A_page_made_elsewhere_is_in_the_tree_and_opens_without_a_page_that_was_not_found()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var view = context.Render<PageView>(parameters => parameters.Add(p => p.Id, garden.Id));
        var shed = await context.Pages.CreateAsync("Shed");

        // Made and opened without the page being told of the change first, as when it is told while it is still reading.
        view.Render(parameters => parameters.Add(p => p.Id, shed.Id));

        await Assert.That(view.FindAll("h1").Select(heading => heading.TextContent.Trim())).IsEquivalentTo(["Shed"]);
        await Assert.That(Titles(view)).IsEquivalentTo(["Garden", "Shed"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_change_to_the_pages_reads_the_tree_again_while_a_page_is_open()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var shed = await context.Pages.CreateAsync("Shed");
        var view = context.Render<PageView>(parameters => parameters.Add(p => p.Id, garden.Id));
        var lists = context.PageStore.Lists;

        await view.InvokeAsync(() => context.Services.GetRequiredService<PageActions>().ArchiveAsync(shed));

        view.WaitForState(() => Titles(view).Count() == 1);
        await Assert.That(Titles(view)).IsEquivalentTo(["Garden"]);
        await Assert.That(context.PageStore.Lists).IsGreaterThan(lists);
    }

    [Test]
    public async Task With_no_page_open_Pages_lists_the_pages_edited_lately_newest_first_with_where_they_are()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        var alarm = await context.Pages.CreateAsync("Alarm codes");
        var start = context.Time.GetUtcNow();
        context.PageStore.SetUpdatedAt(garden.Id, start);
        context.PageStore.SetUpdatedAt(alarm.Id, start.AddHours(1));
        context.PageStore.SetUpdatedAt(plan.Id, start.AddHours(2));

        var screen = Render(context);

        await Assert.That(screen.Find("h1").TextContent.Trim()).IsEqualTo("Pages");
        await Assert.That(screen.Find("#recent-heading").TextContent).Contains("Recently edited");
        await Assert.That(screen.FindAll(".recent li a").Select(link => link.TextContent)).IsEquivalentTo(["Planting plan", "Alarm codes", "Garden"], CollectionOrdering.Matching);
        await Assert.That(screen.FindAll(".recent li").Select(item => item.QuerySelector(".path")?.TextContent)).IsEquivalentTo(["in Garden", null, null], CollectionOrdering.Matching);
        await Assert.That(screen.Find(".recent a").GetAttribute("href")).IsEqualTo($"pages/{plan.Id}");
        // The old list and its Add a page line are gone.
        await Assert.That(screen.FindAll("#new-page-title")).IsEmpty();
        await Assert.That(screen.FindAll(".page-tree")).IsEmpty();
    }

    [Test]
    public async Task With_no_pages_Pages_says_so_and_points_to_the_plus()
    {
        using var context = new AppTestContext();

        var screen = Render(context);

        await Assert.That(screen.Find(".empty-state").TextContent).Contains("No pages yet");
        await Assert.That(screen.FindAll("[role=treeitem]")).IsEmpty();
        await Assert.That(screen.Find("button[aria-label='New page']")).IsNotNull();
    }

    [Test]
    public async Task The_plus_at_the_top_makes_an_untitled_page_and_opens_it()
    {
        using var context = new AppTestContext();
        var screen = Render(context);

        screen.Find("button[aria-label='New page']").Click();

        var made = (await context.Pages.GetTreeAsync()).Single().Page;
        await Assert.That((made.Title, made.DisplayTitle)).IsEqualTo(("", "Untitled"));
        await Assert.That(made.ParentId).IsNull();
        await Assert.That(context.CurrentUri).EndsWith($"/pages/{made.Id}");
    }

    [Test]
    public async Task A_rows_plus_makes_an_untitled_page_inside_it_and_opens_it()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var screen = Render(context);

        Row(screen, "Garden").QuerySelector("button[aria-label='New page inside Garden']")!.Click();

        var made = (await context.Pages.GetTreeAsync()).Single().Children.Single().Page;
        await Assert.That(made.ParentId).IsEqualTo(garden.Id);
        await Assert.That(context.CurrentUri).EndsWith($"/pages/{made.Id}");
    }

    [Test]
    public async Task Finding_a_page_shows_the_matches_and_the_pages_they_are_inside_and_clearing_it_brings_the_rest_back()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        await context.Pages.CreateAsync("Seeds", plan.Id);
        await context.Pages.CreateAsync("Watering", garden.Id);
        await context.Pages.CreateAsync("Alarm codes");
        var screen = Render(context);
        // Collapsed pages are opened up, so that what matches is seen.
        screen.Find("[role=treeitem][aria-label=Garden] .twisty").Click();
        await Assert.That(Titles(screen)).IsEquivalentTo(["Alarm codes", "Garden"], CollectionOrdering.Matching);

        screen.Find("input[aria-label='Find a page']").Input("SEED");

        await Assert.That(Titles(screen)).IsEquivalentTo(["Garden", "Planting plan", "Seeds"], CollectionOrdering.Matching);

        screen.Find("input[aria-label='Find a page']").Input("no such page");

        await Assert.That(Titles(screen)).IsEmpty();
        await Assert.That(screen.Find(".pages-margin [role=status]").TextContent).IsEqualTo("No pages match.");

        screen.Find("input[aria-label='Find a page']").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        await Assert.That(screen.Find("input[aria-label='Find a page']").GetAttribute("value")).IsEqualTo("");
        await Assert.That(Titles(screen)).IsEquivalentTo(["Alarm codes", "Garden"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Escape_with_text_in_the_find_field_tells_the_drawer_it_is_used_and_with_none_does_not()
    {
        using var context = new AppTestContext();
        await context.Pages.CreateAsync("Garden");
        var tree = await context.Pages.GetTreeAsync();
        var keys = new DrawerKeys();
        var margin = context.Render<PagesMargin>(parameters => parameters.Add(p => p.Tree, tree).AddCascadingValue(keys));

        margin.Find("input[aria-label='Find a page']").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        await Assert.That(keys.EscapeUsed).IsFalse();

        margin.Find("input[aria-label='Find a page']").Input("gar");
        margin.Find("input[aria-label='Find a page']").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        await Assert.That(keys.EscapeUsed).IsTrue();
    }

    [Test]
    public async Task A_rows_menu_has_new_page_inside_move_export_archive_and_delete()
    {
        using var context = new AppTestContext();
        await context.Pages.CreateAsync("Garden");
        var screen = Render(context);

        var button = MenuButton(screen, "Garden");
        await Assert.That(button.GetAttribute("aria-label")).IsEqualTo("Actions for Garden");
        button.Click();

        await Assert.That(screen.FindAll("[role=menuitem]").Select(item => item.TextContent.Trim()))
            .IsEquivalentTo(["New page inside", "Move to…", "Export to Markdown…", "Archive", "Delete"], CollectionOrdering.Matching);
        await Assert.That(screen.FindAll("[role=menuitem].danger").Select(item => item.TextContent.Trim())).IsEquivalentTo(["Delete"]);
    }

    [Test]
    public async Task New_page_inside_in_the_menu_makes_and_opens_a_page_inside()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var screen = Render(context);

        Choose(screen, "Garden", "New page inside");

        await Assert.That((await context.Pages.GetTreeAsync()).Single().Children.Single().Page.ParentId).IsEqualTo(garden.Id);
    }

    [Test]
    public async Task Move_to_offers_the_top_level_and_every_page_but_itself_those_inside_it_and_where_it_is()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        await context.Pages.CreateAsync("Seeds", plan.Id);
        await context.Pages.CreateAsync("Work");
        await context.Pages.CreateAsync("Shed", garden.Id);
        var screen = Render(context);

        Choose(screen, "Planting plan", "Move to…");

        await Assert.That(screen.Find("[role=dialog] h2").TextContent).IsEqualTo("Move “Planting plan” to…");
        await Assert.That(screen.FindAll(".targets .target").Select(target => target.TextContent.Trim()))
            .IsEquivalentTo(["The top level", "Garden / Shed", "Work"], CollectionOrdering.Matching);
        // Everything behind the dialog is inert.
        await Assert.That(screen.Find(".app-body").HasAttribute("inert")).IsTrue();
    }

    [Test]
    public async Task Choosing_a_page_in_the_move_dialog_moves_the_page_there_and_closes_it()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        var work = await context.Pages.CreateAsync("Work");
        var screen = Render(context);
        Choose(screen, "Planting plan", "Move to…");

        screen.FindAll(".targets .target").Single(target => target.TextContent.Trim() == "Work").Click();

        await Assert.That((await context.Pages.FindAsync(plan.Id))!.ParentId).IsEqualTo(work.Id);
        await Assert.That(screen.FindAll("[role=dialog]")).IsEmpty();
        await Assert.That(Row(screen, "Planting plan").GetAttribute("aria-level")).IsEqualTo("2");
    }

    [Test]
    public async Task Choosing_the_top_level_moves_a_page_out()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        var screen = Render(context);
        Choose(screen, "Planting plan", "Move to…");

        screen.Find(".targets .target").Click();

        await Assert.That((await context.Pages.FindAsync(plan.Id))!.ParentId).IsNull();
    }

    [Test]
    public async Task The_move_dialog_finds_pages_by_title_and_enter_chooses_the_first()
    {
        using var context = new AppTestContext();
        var shed = await context.Pages.CreateAsync("Shed");
        await context.Pages.CreateAsync("Garden");
        var greenhouse = await context.Pages.CreateAsync("Greenhouse");
        var screen = Render(context);
        Choose(screen, "Shed", "Move to…");
        await Assert.That(screen.FindAll(".targets .target")).Count().IsEqualTo(2);

        screen.Find("#move-page-find").Input("GREEN");
        await Assert.That(screen.FindAll(".targets .target").Select(target => target.TextContent.Trim())).IsEquivalentTo(["Greenhouse"]);
        screen.Find(".move-page").Submit();

        await Assert.That((await context.Pages.FindAsync(shed.Id))!.ParentId).IsEqualTo(greenhouse.Id);
    }

    [Test]
    public async Task The_move_dialog_says_when_nothing_matches_and_escape_closes_it_without_moving()
    {
        using var context = new AppTestContext();
        var shed = await context.Pages.CreateAsync("Shed");
        await context.Pages.CreateAsync("Garden");
        var screen = Render(context);
        Choose(screen, "Shed", "Move to…");

        screen.Find("#move-page-find").Input("zzz");
        await Assert.That(screen.Find(".none").TextContent).IsEqualTo("No pages match.");
        screen.Find(".backdrop").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        await Assert.That(screen.FindAll("[role=dialog]")).IsEmpty();
        await Assert.That((await context.Pages.FindAsync(shed.Id))!.ParentId).IsNull();
    }

    [Test]
    public async Task Delete_moves_the_page_and_those_inside_it_to_the_trash_at_once_and_undo_brings_them_back()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        await context.Pages.CreateAsync("Seeds", plan.Id);
        await context.Pages.CreateAsync("Work");
        var screen = Render(context);

        Choose(screen, "Garden", "Delete");

        await Assert.That(screen.FindAll("[role=dialog]")).IsEmpty();
        await Assert.That(Titles(screen)).IsEquivalentTo(["Work"]);
        await Assert.That(screen.Find(".toast").TextContent).Contains("“Garden” and the 2 pages inside it moved to the trash");

        screen.Find(".toast-action").Click();

        await Assert.That(PageService.Flatten(await context.Pages.GetTreeAsync()).Count()).IsEqualTo(4);
        await Assert.That(Titles(screen)).IsEquivalentTo(["Garden", "Planting plan", "Seeds", "Work"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Deleting_the_open_page_leaves_it_for_Pages()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        await context.Pages.CreateAsync("Work");
        var screen = Render(context);
        context.Services.GetRequiredService<NavigationManager>().NavigateTo($"pages/{garden.Id}");

        Choose(screen, "Garden", "Delete");

        await Assert.That(context.CurrentUri).EndsWith("/pages");
        await Assert.That(screen.Find(".toast").TextContent).Contains("“Garden” moved to the trash");
    }

    [Test]
    public async Task Archive_hides_the_page_with_its_own_toast_and_undo_that_conflicts_says_so()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        await context.Pages.CreateAsync("Planting plan", garden.Id);
        var screen = Render(context);

        Choose(screen, "Garden", "Archive");

        await Assert.That(Titles(screen)).IsEmpty();
        await Assert.That(screen.Find(".toast").TextContent).Contains("“Garden” and the 1 page inside it archived");
        context.PageStore.ChangeElsewhere(garden.Id);

        screen.Find(".toast-action").Click();

        await Assert.That(screen.Find(".toast").TextContent).Contains("“Garden” was changed somewhere else, so it wasn't unarchived.");
        await Assert.That(await context.Pages.GetTreeAsync()).IsEmpty();
    }

    [Test]
    public async Task Archiving_a_page_that_was_changed_elsewhere_says_so_and_shows_the_latest()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var screen = Render(context);
        context.PageStore.ChangeElsewhere(garden.Id);

        Choose(screen, "Garden", "Archive");

        await Assert.That(screen.Find(".toast").TextContent).Contains("“Garden” was changed somewhere else, so it wasn't archived.");
        await Assert.That(Titles(screen)).IsEquivalentTo(["Garden"]);
    }

    [Test]
    public async Task Dragging_a_page_onto_another_puts_it_inside_and_marks_where_it_would_go()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan");
        var screen = Render(context);

        Row(screen, "Planting plan").DragStart();
        Row(screen, "Garden").DragEnter();
        await Assert.That(Row(screen, "Garden").ClassList).Contains("over");
        Row(screen, "Garden").Drop();

        await Assert.That((await context.Pages.FindAsync(plan.Id))!.ParentId).IsEqualTo(garden.Id);
        await Assert.That(Row(screen, "Planting plan").GetAttribute("aria-level")).IsEqualTo("2");
        await Assert.That(screen.FindAll(".over")).IsEmpty();
    }

    [Test]
    public async Task A_page_inside_another_can_be_dragged_to_the_top_level_which_shows_only_while_dragging()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        await context.Pages.CreateAsync("Work");
        var screen = Render(context);
        await Assert.That(screen.FindAll(".drop-top")).IsEmpty();

        Row(screen, "Planting plan").DragStart();
        await Assert.That(screen.Find(".drop-top").TextContent.Trim()).IsEqualTo("Move to the top level");
        screen.Find(".drop-top").DragEnter();
        await Assert.That(screen.Find(".drop-top").ClassList).Contains("over");
        screen.Find(".drop-top").Drop();

        await Assert.That((await context.Pages.FindAsync(plan.Id))!.ParentId).IsNull();
        await Assert.That(screen.FindAll(".drop-top")).IsEmpty();
        // A page already at the top level has nowhere further to go.
        Row(screen, "Work").DragStart();
        await Assert.That(screen.FindAll(".drop-top")).IsEmpty();
    }

    [Test]
    public async Task Dragging_a_page_onto_one_beneath_it_is_refused_and_says_why()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        await context.Pages.CreateAsync("Planting plan", garden.Id);
        var screen = Render(context);

        Row(screen, "Garden").DragStart();
        Row(screen, "Planting plan").DragEnter();
        await Assert.That(Row(screen, "Planting plan").ClassList).DoesNotContain("over");
        Row(screen, "Planting plan").Drop();

        await Assert.That(screen.Find(".toast").TextContent).Contains("A page can't be moved into itself or a page beneath it.");
        await Assert.That((await context.Pages.FindAsync(garden.Id))!.ParentId).IsNull();
    }

    [Test]
    public async Task A_move_of_a_page_changed_elsewhere_says_so()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan");
        var screen = Render(context);
        context.PageStore.ChangeElsewhere(plan.Id);

        Row(screen, "Planting plan").DragStart();
        Row(screen, "Garden").Drop();

        await Assert.That(screen.Find(".toast").TextContent).Contains("“Planting plan” was changed somewhere else, so it wasn't moved.");
        await Assert.That((await context.Pages.FindAsync(plan.Id))!.ParentId).IsNull();
        await Assert.That(garden.Id).IsNotEqualTo(Guid.Empty);
    }

    [Test]
    public async Task Export_in_the_menu_exports_that_page()
    {
        using var context = new AppTestContext();
        await context.Pages.CreateAsync("Garden plan");
        context.JSInterop.Setup<string?>("avysen.chooseFolder", "export").SetResult("/home/someone/Notes");
        var screen = Render(context);

        Choose(screen, "Garden plan", "Export to Markdown…");

        await Assert.That(context.ExportStore.Files.Keys).IsEquivalentTo([Path.Combine("/home/someone/Notes", "Garden plan.md")]);
        await Assert.That(screen.Find(".toast").TextContent).Contains("Exported to");
    }

    private static IRenderedComponent<MainLayout> Render(AppTestContext context, Guid? open = null) =>
        context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<PageView>(
            open is { } id ? new Dictionary<string, object?> { ["Id"] = id } : null)));

    private static AngleSharp.Dom.IElement Row<T>(IRenderedComponent<T> screen, string title) where T : IComponent =>
        screen.FindAll("[role=treeitem]").Single(row => row.GetAttribute("aria-label") == title);

    private static IEnumerable<string> Titles<T>(IRenderedComponent<T> screen) where T : IComponent =>
        screen.FindAll("[role=treeitem]").Select(row => row.GetAttribute("aria-label")!);

    private static AngleSharp.Dom.IElement MenuButton<T>(IRenderedComponent<T> screen, string title) where T : IComponent =>
        Row(screen, title).QuerySelector("button[aria-haspopup=menu]")!;

    private static void Choose<T>(IRenderedComponent<T> screen, string title, string item) where T : IComponent
    {
        MenuButton(screen, title).Click();
        screen.FindAll("[role=menuitem]").Single(menuItem => menuItem.TextContent.Trim() == item).Click();
    }
}
