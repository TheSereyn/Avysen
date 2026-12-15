using AngleSharp.Dom;
using Avysen.Core.Pages;
using Avysen.UI.Components;
using Avysen.UI.Layout;
using Avysen.UI.Pages;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Assertions.Enums;

namespace Avysen.UI.Tests.Areas;

/// <summary>An Area's margin (#197): its open tasks and its pages, the pages opened beside it, adding, hiding and removing pages.</summary>
public class AreaMarginTests
{
    [Test]
    public async Task The_margin_shows_the_areas_marker_and_name_with_its_menu_then_open_tasks_with_a_count_then_the_pages()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Tasks.CreateAsync("Mow the lawn", home.Id);
        await context.Tasks.CreateAsync("Fix the gate", home.Id);
        var done = await context.Tasks.CreateAsync("Paint the shed", home.Id);
        await context.Tasks.SetStatusAsync(done, Avysen.Core.Tasks.WorkTaskStatus.Done);
        var renovation = await context.Pages.CreateAsync("Home renovation");
        await context.Pages.CreateAsync("Bathroom", renovation.Id);
        await context.Pages.AddToAreaAsync(renovation, home.Id);

        var screen = Render(context, home.Id);

        await Assert.That(screen.Find(".page").ClassList).Contains("resizable");
        await Assert.That(screen.Find(".area-margin h2 .area-colour-red .name").TextContent).IsEqualTo("Home");
        await Assert.That(screen.Find(".area-margin .heading button[aria-haspopup=menu]").GetAttribute("aria-label")).IsEqualTo("Actions for Home");
        await Assert.That(screen.Find(".area-margin .open-tasks .label").TextContent).IsEqualTo("Open tasks");
        await Assert.That(screen.Find(".area-margin .open-tasks .count").TextContent).IsEqualTo("2 open");
        await Assert.That(screen.Find(".area-margin .pages-heading h3").TextContent).IsEqualTo("Pages");
        await Assert.That(Titles(screen)).IsEquivalentTo(["Home renovation", "Bathroom"], CollectionOrdering.Matching);
        await Assert.That(Row(screen, "Bathroom").GetAttribute("aria-level")).IsEqualTo("2");
        await Assert.That(screen.Find(".drawer-toggle").TextContent.Trim()).IsEqualTo("Home");
    }

    [Test]
    public async Task The_margin_has_the_areas_menu_with_the_same_actions_as_the_sidebar()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var screen = Render(context, home.Id);

        screen.Find(".area-margin .heading button[aria-haspopup=menu]").Click();

        await Assert.That(screen.FindAll("[role=menuitem]").Select(item => item.TextContent.Trim()))
            .IsEquivalentTo(["Settings…", "New area inside", "Move to…", "Archive", "Delete"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task With_no_pages_the_margin_says_so_and_points_to_the_plus()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");

        var screen = Render(context, home.Id);

        await Assert.That(screen.Find(".area-margin .none").TextContent).Contains("No pages yet");
        await Assert.That(screen.FindAll("[role=tree]")).IsEmpty();
    }

    [Test]
    public async Task The_open_tasks_list_the_areas_open_tasks_with_the_date_at_the_end_of_each_row_then_the_sub_areas()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Areas.CreateAsync("Garden", home.Id);
        var today = DateOnly.FromDateTime(context.Time.GetLocalNow().DateTime);
        var due = await context.Tasks.CreateAsync("Mow the lawn", home.Id);
        await context.Tasks.RescheduleAsync(due, today);
        await context.Tasks.CreateAsync("Fix the gate", home.Id);
        var done = await context.Tasks.CreateAsync("Paint the shed", home.Id);
        await context.Tasks.SetStatusAsync(done, Avysen.Core.Tasks.WorkTaskStatus.Done);
        await context.Tasks.CreateAsync("Elsewhere");

        var screen = Render(context, home.Id);

        await Assert.That(screen.FindAll(".task-row .title").Select(link => link.TextContent)).IsEquivalentTo(["Mow the lawn", "Fix the gate"], CollectionOrdering.Matching);
        var row = screen.FindAll(".task-row").First();
        await Assert.That(row.QuerySelector(".task.date-end .due")!.TextContent.Trim()).IsEqualTo("Today");
        await Assert.That(row.QuerySelector(".margin")).IsNull();
        await Assert.That(screen.Find("section[aria-labelledby=tasks-heading] h2").TextContent).Contains("Open tasks");
        await Assert.That(screen.Find("section[aria-labelledby=tasks-heading] h2").TextContent).Contains("2");

        var sections = screen.FindAll("section h2").Select(heading => heading.TextContent.Trim()).ToList();
        await Assert.That(sections[0]).StartsWith("Open tasks");
        await Assert.That(sections[1]).IsEqualTo("Sub-areas");
        await Assert.That(screen.FindAll(".area-list a").Select(link => link.TextContent)).IsEquivalentTo(["Garden"]);
        await Assert.That(screen.Find(".open-tasks").GetAttribute("aria-current")).IsEqualTo("page");
    }

    [Test]
    public async Task A_new_task_is_made_in_the_area_and_the_count_follows()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var screen = Render(context, home.Id);

        screen.Find("section[aria-labelledby=tasks-heading] input").Change("Fix the gate");
        screen.Find("section[aria-labelledby=tasks-heading] form").Submit();

        await Assert.That((await context.Tasks.ListAsync(home.Id)).Count).IsEqualTo(1);
        screen.WaitForState(() => screen.Find(".open-tasks .count").TextContent.StartsWith('1'));
    }

    [Test]
    public async Task Choosing_a_page_opens_it_beside_the_margin_with_the_area_first_in_its_breadcrumb_and_keeps_the_margin()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var renovation = await context.Pages.CreateAsync("Home renovation");
        var bathroom = await context.Pages.CreateAsync("Bathroom", renovation.Id);
        await context.Pages.AddToAreaAsync(renovation, home.Id);
        var screen = RenderView(context, home.Id);
        var tree = screen.FindComponent<MarginTree>().Instance;

        Row(screen, "Bathroom").Click();

        await Assert.That(context.CurrentUri).EndsWith($"/areas/{home.Id}/pages/{bathroom.Id}");

        // The address brings the same screen the page, which is how the margin isn't drawn again.
        screen.Render(parameters => parameters.Add(p => p.AreaId, home.Id).Add(p => p.Id, bathroom.Id));

        await Assert.That(ReferenceEquals(screen.FindComponent<MarginTree>().Instance, tree)).IsTrue();
        await Assert.That(screen.Find("h1").TextContent.Trim()).IsEqualTo("Bathroom");
        await Assert.That(screen.FindAll(".breadcrumbs a").Select(link => link.TextContent)).IsEquivalentTo(["Home", "Home renovation"], CollectionOrdering.Matching);
        await Assert.That(screen.Find(".breadcrumbs a").GetAttribute("href")).IsEqualTo($"areas/{home.Id}");
        await Assert.That(screen.FindAll(".breadcrumbs a").Last().GetAttribute("href")).IsEqualTo($"areas/{home.Id}/pages/{renovation.Id}");
        await Assert.That(Row(screen, "Bathroom").GetAttribute("aria-selected")).IsEqualTo("true");
        await Assert.That(screen.Find(".open-tasks").HasAttribute("aria-current")).IsFalse();
    }

    [Test]
    public async Task A_page_that_is_not_in_the_area_is_not_shown_in_it()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var manual = await context.Pages.CreateAsync("Boiler manual");

        var screen = Render(context, home.Id, manual.Id);

        await Assert.That(screen.FindAll("p").Select(paragraph => paragraph.TextContent)).Contains(text => text.Contains("This page isn't in Home"));
        await Assert.That(screen.FindAll("[role=textbox], .document-editor")).IsEmpty();
    }

    [Test]
    public async Task Moving_to_another_area_shows_that_areas_margin_in_the_same_screen()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var work = await context.Areas.CreateAsync("Work");
        var shed = await context.Pages.CreateAsync("Shed");
        var plan = await context.Pages.CreateAsync("Plan");
        await context.Pages.AddToAreaAsync(shed, home.Id);
        await context.Pages.AddToAreaAsync(plan, work.Id);
        var screen = RenderView(context, home.Id);
        await Assert.That(Titles(screen)).IsEquivalentTo(["Shed"]);

        screen.Render(parameters => parameters.Add(p => p.AreaId, work.Id).Add(p => p.Id, null));

        await Assert.That(Titles(screen)).IsEquivalentTo(["Plan"]);
        await Assert.That(screen.Find(".area-margin h2").TextContent.Trim()).IsEqualTo("Work");
    }

    [Test]
    public async Task The_plus_beside_Pages_opens_Add_pages_with_the_whole_page_tree()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var renovation = await context.Pages.CreateAsync("Home renovation");
        await context.Pages.CreateAsync("Bathroom", renovation.Id);
        await context.Pages.CreateAsync("Alarm codes");
        var screen = Render(context, home.Id);

        screen.Find(".pages-heading button[aria-label='Add pages to Home']").Click();

        await Assert.That(screen.Find("[role=dialog] h2").TextContent).IsEqualTo("Add pages to Home");
        await Assert.That(screen.Find(".app-body").HasAttribute("inert")).IsTrue();
        await Assert.That(DialogTitles(screen)).IsEquivalentTo(["Alarm codes", "Home renovation", "Bathroom"], CollectionOrdering.Matching);
        await Assert.That(DialogRow(screen, "Bathroom").GetAttribute("aria-level")).IsEqualTo("2");
        await Assert.That(DialogRow(screen, "Home renovation").GetAttribute("aria-expanded")).IsEqualTo("true");
    }

    [Test]
    public async Task Choosing_a_page_brings_the_pages_inside_it_which_show_as_included_beneath_it()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var renovation = await context.Pages.CreateAsync("Home renovation");
        var bathroom = await context.Pages.CreateAsync("Bathroom", renovation.Id);
        await context.Pages.CreateAsync("Tile options", bathroom.Id);
        var screen = Render(context, home.Id);
        screen.Find(".pages-heading button[aria-label='Add pages to Home']").Click();

        DialogRow(screen, "Home renovation").Click();

        await Assert.That(DialogRow(screen, "Home renovation, Added").GetAttribute("aria-selected")).IsEqualTo("true");
        await Assert.That(DialogRow(screen, "Bathroom, Included").GetAttribute("aria-selected")).IsEqualTo("true");
        await Assert.That(DialogRow(screen, "Tile options, Included").GetAttribute("aria-selected")).IsEqualTo("true");
        await Assert.That(screen.Find("[role=dialog] [role=status]").TextContent).Contains("Added Home renovation, with 2 pages inside it.");
        // The margin behind shows the same.
        await Assert.That(Titles(screen)).IsEquivalentTo(["Home renovation", "Bathroom", "Tile options"], CollectionOrdering.Matching);
        await Assert.That((await context.Pages.GetAreaTreeAsync(home.Id)).Single().State).IsEqualTo(AreaPageState.Added);
    }

    [Test]
    public async Task A_page_at_any_level_can_be_chosen_and_brings_only_itself_and_the_pages_inside_it()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var renovation = await context.Pages.CreateAsync("Home renovation");
        var bathroom = await context.Pages.CreateAsync("Bathroom", renovation.Id);
        await context.Pages.CreateAsync("Tile options", bathroom.Id);
        var screen = Render(context, home.Id);
        screen.Find(".pages-heading button[aria-label='Add pages to Home']").Click();

        DialogRow(screen, "Bathroom").Click();

        await Assert.That(DialogRow(screen, "Bathroom, Added").GetAttribute("aria-selected")).IsEqualTo("true");
        await Assert.That(DialogRow(screen, "Tile options, Included").GetAttribute("aria-selected")).IsEqualTo("true");
        await Assert.That(DialogRow(screen, "Home renovation").GetAttribute("aria-selected")).IsEqualTo("false");
        await Assert.That(Titles(screen)).IsEquivalentTo(["Bathroom", "Tile options"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Pages_already_in_the_area_show_as_chosen_and_choosing_them_again_changes_nothing()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var renovation = await context.Pages.CreateAsync("Home renovation");
        await context.Pages.AddToAreaAsync(renovation, home.Id);
        await context.Pages.CreateAsync("Alarm codes");
        var screen = Render(context, home.Id);
        screen.Find(".pages-heading button[aria-label='Add pages to Home']").Click();

        await Assert.That(DialogRow(screen, "Home renovation, Added").GetAttribute("aria-selected")).IsEqualTo("true");
        await Assert.That(DialogRow(screen, "Alarm codes").GetAttribute("aria-selected")).IsEqualTo("false");

        DialogRow(screen, "Home renovation, Added").Click();

        await Assert.That(await context.Pages.GetAreaTreeAsync(home.Id)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Choosing_a_page_twice_while_its_add_is_saving_adds_it_once()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Pages.CreateAsync("Alarm codes");
        var screen = Render(context, home.Id);
        screen.Find(".pages-heading button[aria-label='Add pages to Home']").Click();
        var saving = new TaskCompletionSource();
        context.PageStore.HoldAreaEntrySaves = saving.Task;

        // A double-click, or Enter pressed twice, reaches the row again before the first add has finished.
        DialogRow(screen, "Alarm codes").Click();
        DialogRow(screen, "Alarm codes").Click();
        saving.SetResult();
        screen.WaitForAssertion(() => DialogRow(screen, "Alarm codes, Added"));

        await Assert.That(context.PageStore.AreaEntrySaves).IsEqualTo(1);
        await Assert.That(context.PageStore.AreaEntries.Count()).IsEqualTo(1);
        await Assert.That(screen.FindAll(".toast")).IsEmpty();
        await Assert.That(await context.Pages.GetAreaTreeAsync(home.Id)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Find_a_page_narrows_the_tree_to_the_matches_and_the_pages_they_are_inside()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var renovation = await context.Pages.CreateAsync("Home renovation");
        var bathroom = await context.Pages.CreateAsync("Bathroom", renovation.Id);
        await context.Pages.CreateAsync("Tile options", bathroom.Id);
        await context.Pages.CreateAsync("Alarm codes");
        var screen = Render(context, home.Id);
        screen.Find(".pages-heading button[aria-label='Add pages to Home']").Click();

        screen.Find("[role=dialog] input[type=search]").Input("tile");

        await Assert.That(DialogTitles(screen)).IsEquivalentTo(["Home renovation", "Bathroom", "Tile options"], CollectionOrdering.Matching);

        screen.Find("[role=dialog] input[type=search]").Input("zzz");

        await Assert.That(screen.Find("[role=dialog] .none").TextContent).Contains("No pages match");
    }

    [Test]
    public async Task Done_closes_the_dialog_and_gives_the_page_back_its_focus_and_the_pages_stay_added()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Pages.CreateAsync("Alarm codes");
        var screen = Render(context, home.Id);
        screen.Find(".pages-heading button[aria-label='Add pages to Home']").Click();
        DialogRow(screen, "Alarm codes").Click();

        screen.FindAll("[role=dialog] button").Single(button => button.TextContent.Trim() == "Done").Click();

        await Assert.That(screen.FindAll("[role=dialog]")).IsEmpty();
        await Assert.That(screen.Find(".app-body").HasAttribute("inert")).IsFalse();
        await Assert.That(Titles(screen)).IsEquivalentTo(["Alarm codes"]);
    }

    [Test]
    public async Task Escape_closes_the_dialog_without_changing_anything()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Pages.CreateAsync("Alarm codes");
        var screen = Render(context, home.Id);
        screen.Find(".pages-heading button[aria-label='Add pages to Home']").Click();

        screen.Find("[role=dialog]").Closest(".backdrop")!.KeyDown(new KeyboardEventArgs { Key = "Escape" });

        await Assert.That(screen.FindAll("[role=dialog]")).IsEmpty();
        await Assert.That(await context.Pages.GetAreaTreeAsync(home.Id)).IsEmpty();
    }

    [Test]
    public async Task An_added_page_has_Remove_from_the_area_and_removing_it_takes_the_pages_it_brought()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var renovation = await context.Pages.CreateAsync("Home renovation");
        await context.Pages.CreateAsync("Bathroom", renovation.Id);
        await context.Pages.AddToAreaAsync(renovation, home.Id);
        var screen = Render(context, home.Id);

        Row(screen, "Home renovation").QuerySelector("button[aria-haspopup=menu]")!.Click();
        await Assert.That(screen.FindAll("[role=menuitem]").First().TextContent.Trim()).IsEqualTo("Remove from Home");
        screen.FindAll("[role=menuitem]").First().Click();

        await Assert.That(await context.Pages.GetAreaTreeAsync(home.Id)).IsEmpty();
        await Assert.That(screen.FindAll(".area-margin [role=treeitem]")).IsEmpty();
        await Assert.That(screen.Find(".area-margin .none").TextContent).Contains("No pages yet");
    }

    [Test]
    public async Task A_page_inside_an_added_one_has_Hide_in_the_area_and_hiding_it_hides_the_pages_inside_it()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var renovation = await context.Pages.CreateAsync("Home renovation");
        var bathroom = await context.Pages.CreateAsync("Bathroom", renovation.Id);
        await context.Pages.CreateAsync("Tile options", bathroom.Id);
        await context.Pages.AddToAreaAsync(renovation, home.Id);
        var screen = Render(context, home.Id);

        Row(screen, "Bathroom").QuerySelector("button[aria-haspopup=menu]")!.Click();
        await Assert.That(screen.FindAll("[role=menuitem]").First().TextContent.Trim()).IsEqualTo("Hide in Home");
        screen.FindAll("[role=menuitem]").First().Click();

        await Assert.That(Titles(screen)).IsEquivalentTo(["Home renovation"]);
        // The pages are still there, and the other Areas are untouched.
        await Assert.That(await context.Pages.ListAreasAsync(bathroom)).IsEmpty();
        await Assert.That((await context.Pages.GetAreaTreeAsync(home.Id, includeHidden: true)).Single().Children.Single().State).IsEqualTo(AreaPageState.Hidden);
    }

    [Test]
    public async Task The_eye_shows_hidden_pages_in_muted_italics_with_a_hidden_icon_and_Show_in_the_area_brings_one_back()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var renovation = await context.Pages.CreateAsync("Home renovation");
        var bathroom = await context.Pages.CreateAsync("Bathroom", renovation.Id);
        await context.Pages.CreateAsync("Tile options", bathroom.Id);
        await context.Pages.AddToAreaAsync(renovation, home.Id);
        await context.Pages.HideInAreaAsync(bathroom, home.Id);
        var screen = Render(context, home.Id);
        var eye = screen.Find(".pages-heading button.eye");
        await Assert.That(Titles(screen)).IsEquivalentTo(["Home renovation"]);
        await Assert.That(eye.GetAttribute("aria-pressed")).IsEqualTo("false");
        await Assert.That(eye.GetAttribute("aria-label")).IsEqualTo("Show hidden pages");

        eye.Click();

        await Assert.That(screen.Find(".pages-heading button.eye").GetAttribute("aria-pressed")).IsEqualTo("true");
        await Assert.That(Titles(screen)).IsEquivalentTo(["Home renovation", "Bathroom", "Tile options"], CollectionOrdering.Matching);
        foreach (var title in new[] { "Bathroom", "Tile options" })
        {
            await Assert.That(Row(screen, title).QuerySelector(".title")!.ClassList).Contains("muted");
            await Assert.That(Row(screen, title).QuerySelector(".title")!.ClassList).Contains("italic");
            await Assert.That(Row(screen, title).QuerySelector(".item-icon svg")).IsNotNull();
        }

        await Assert.That(Row(screen, "Home renovation").QuerySelector(".title")!.ClassList).DoesNotContain("muted");

        Row(screen, "Bathroom").QuerySelector("button[aria-haspopup=menu]")!.Click();
        await Assert.That(screen.FindAll("[role=menuitem]").First().TextContent.Trim()).IsEqualTo("Show in Home");
        screen.FindAll("[role=menuitem]").First().Click();

        await Assert.That((await context.Pages.GetAreaTreeAsync(home.Id)).Single().Children.Single().State).IsEqualTo(AreaPageState.Included);
        // Nothing is hidden now, so there is nothing for the eye to show.
        await Assert.That(screen.FindAll(".pages-heading button.eye")).IsEmpty();
        await Assert.That(Titles(screen)).IsEquivalentTo(["Home renovation", "Bathroom", "Tile options"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_page_inside_a_hidden_one_has_no_area_action_of_its_own()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var renovation = await context.Pages.CreateAsync("Home renovation");
        var bathroom = await context.Pages.CreateAsync("Bathroom", renovation.Id);
        await context.Pages.CreateAsync("Tile options", bathroom.Id);
        await context.Pages.AddToAreaAsync(renovation, home.Id);
        await context.Pages.HideInAreaAsync(bathroom, home.Id);
        var screen = Render(context, home.Id);
        screen.Find(".pages-heading button.eye").Click();

        Row(screen, "Tile options").QuerySelector("button[aria-haspopup=menu]")!.Click();

        await Assert.That(screen.FindAll("[role=menuitem]").Select(item => item.TextContent.Trim())).DoesNotContain("Hide in Home");
        await Assert.That(screen.FindAll("[role=menuitem]").Select(item => item.TextContent.Trim())).DoesNotContain("Remove from Home");
    }

    [Test]
    public async Task The_area_actions_come_first_in_a_pages_menu_then_the_pages_own_actions()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var renovation = await context.Pages.CreateAsync("Home renovation");
        await context.Pages.CreateAsync("Bathroom", renovation.Id);
        await context.Pages.AddToAreaAsync(renovation, home.Id);
        var screen = Render(context, home.Id);

        Row(screen, "Home renovation").QuerySelector("button[aria-haspopup=menu]")!.Click();
        await Assert.That(screen.FindAll("[role=menuitem]").Select(item => item.TextContent.Trim()))
            .IsEquivalentTo(["Remove from Home", "New page inside", "Move to…", "Export to Markdown…", "Archive", "Delete"], CollectionOrdering.Matching);
        await Assert.That(screen.Find("[role=menuitem].danger").TextContent.Trim()).IsEqualTo("Delete");
    }

    [Test]
    public async Task New_page_inside_makes_the_page_in_the_area_and_opens_it_there()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var renovation = await context.Pages.CreateAsync("Home renovation");
        await context.Pages.AddToAreaAsync(renovation, home.Id);
        var screen = Render(context, home.Id);

        Row(screen, "Home renovation").QuerySelector("button[aria-haspopup=menu]")!.Click();
        screen.FindAll("[role=menuitem]").Single(item => item.TextContent.Trim() == "New page inside").Click();

        var created = (await context.Pages.GetAreaTreeAsync(home.Id)).Single().Children.Single();
        await Assert.That((created.Page.Title, created.Page.DisplayTitle)).IsEqualTo(("", "Untitled"));
        await Assert.That(created.State).IsEqualTo(AreaPageState.Included);
        await Assert.That(context.CurrentUri).EndsWith($"/areas/{home.Id}/pages/{created.Page.Id}");
        screen.WaitForState(() => Titles(screen).Count() == 2);
    }

    [Test]
    public async Task Archiving_the_open_page_returns_to_the_area_and_the_margin_drops_it()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var plan = await context.Pages.CreateAsync("Garden plan");
        await context.Pages.AddToAreaAsync(plan, home.Id);
        var view = context.Render<PageView>(parameters => parameters.Add(p => p.AreaId, home.Id).Add(p => p.Id, plan.Id));
        await Assert.That(view.Find("h1").TextContent.Trim()).IsEqualTo("Garden plan");

        Row(view, "Garden plan").QuerySelector("button[aria-haspopup=menu]")!.Click();
        view.FindAll("[role=menuitem]").Single(item => item.TextContent.Trim() == "Archive").Click();

        await Assert.That(context.CurrentUri).EndsWith($"/areas/{home.Id}");
        view.WaitForState(() => Titles(view).Count() == 0);
    }

    [Test]
    public async Task Renaming_the_open_page_shows_the_new_title_in_the_margin_and_its_row_acts_on_the_saved_page()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var plan = await context.Pages.CreateAsync("");
        await context.Pages.AddToAreaAsync(plan, home.Id);
        var view = context.Render<PageView>(parameters => parameters.Add(p => p.AreaId, home.Id).Add(p => p.Id, plan.Id));
        await Assert.That(Titles(view)).IsEquivalentTo(["Untitled"]);

        view.Find("#page-title").Change("Garden plan");

        view.WaitForState(() => Titles(view).SequenceEqual(["Garden plan"]));
        Row(view, "Garden plan").QuerySelector("button[aria-haspopup=menu]")!.Click();
        view.FindAll("[role=menuitem]").Single(item => item.TextContent.Trim() == "Archive").Click();

        // The row had the revision the rename saved, so the archive was not refused as a conflict.
        await Assert.That(context.CurrentUri).EndsWith($"/areas/{home.Id}");
        view.WaitForState(() => Titles(view).Count() == 0);
        await Assert.That((await context.Pages.FindAsync(plan.Id))!.IsArchived).IsTrue();
    }

    [Test]
    public async Task Changing_the_width_of_the_open_page_leaves_its_margin_row_acting_on_the_saved_revision()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var plan = await context.Pages.CreateAsync("Garden plan");
        await context.Pages.AddToAreaAsync(plan, home.Id);
        var view = context.Render<PageView>(parameters => parameters.Add(p => p.AreaId, home.Id).Add(p => p.Id, plan.Id));

        view.Find(".summary-line button").Click();
        Row(view, "Garden plan").QuerySelector("button[aria-haspopup=menu]")!.Click();
        view.FindAll("[role=menuitem]").Single(item => item.TextContent.Trim() == "Archive").Click();

        view.WaitForState(() => Titles(view).Count() == 0);
        await Assert.That((await context.Pages.FindAsync(plan.Id))!.IsArchived).IsTrue();
    }

    [Test]
    public async Task A_read_of_the_area_s_pages_that_finishes_after_a_newer_one_is_not_shown()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var page = await context.Pages.CreateAsync("");
        await context.Pages.AddToAreaAsync(page, home.Id);
        var screen = Render(context, home.Id);
        var actions = context.Services.GetRequiredService<PageActions>();

        // A read that began before the page was renamed is still going when the rename has been read and shown.
        var release = context.PageStore.HoldNextListOfAll();
        await screen.InvokeAsync(actions.OpenPageWasSaved);
        await context.Pages.RenameAsync(page, "Weekly sync");
        await screen.InvokeAsync(actions.OpenPageWasSaved);
        screen.WaitForState(() => Titles(screen).SequenceEqual(["Weekly sync"]));

        await screen.InvokeAsync(release);
        await Task.Delay(100);
        await Assert.That(Titles(screen)).IsEquivalentTo(["Weekly sync"]);
    }

    private static IRenderedComponent<MainLayout> Render(AppTestContext context, Guid areaId, Guid? pageId = null)
    {
        var parameters = new Dictionary<string, object?> { ["AreaId"] = areaId };
        if (pageId is { } id)
        {
            parameters["Id"] = id;
        }

        return context.Render<MainLayout>(p => p.Add(x => x.Body, AppTestContext.Page<PageView>(parameters)));
    }

    private static IRenderedComponent<PageView> RenderView(AppTestContext context, Guid areaId) =>
        context.Render<PageView>(parameters => parameters.Add(p => p.AreaId, areaId));

    private static IElement Row<T>(IRenderedComponent<T> screen, string title) where T : Microsoft.AspNetCore.Components.IComponent =>
        screen.FindAll(".area-margin [role=treeitem]").Single(row => row.GetAttribute("aria-label") == title);

    private static IEnumerable<string> Titles<T>(IRenderedComponent<T> screen) where T : Microsoft.AspNetCore.Components.IComponent =>
        screen.FindAll(".area-margin [role=treeitem]").Select(row => row.GetAttribute("aria-label")!);

    private static IElement DialogRow<T>(IRenderedComponent<T> screen, string label) where T : Microsoft.AspNetCore.Components.IComponent =>
        screen.FindAll("[role=dialog] [role=treeitem]").Single(row => row.GetAttribute("aria-label") == label);

    private static IEnumerable<string> DialogTitles<T>(IRenderedComponent<T> screen) where T : Microsoft.AspNetCore.Components.IComponent =>
        screen.FindAll("[role=dialog] [role=treeitem]").Select(row => row.GetAttribute("aria-label")!);
}
