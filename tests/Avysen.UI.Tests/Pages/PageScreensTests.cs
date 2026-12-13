using Avysen.Core.Pages;
using Avysen.UI.Areas;
using Avysen.UI.Layout;
using Avysen.UI.Pages;
using Bunit;
using TUnit.Assertions.Enums;

namespace Avysen.UI.Tests.Pages;

public class PageScreensTests
{
    [Test]
    public async Task Creating_a_page_shows_it_in_the_tree()
    {
        using var context = new AppTestContext();
        var screen = context.Render<PagesPage>();
        await Assert.That(screen.Find(".empty-state").TextContent).Contains("No pages yet");

        screen.Find("#new-page-title").Change("  Meeting notes ");
        screen.Find("#new-page-title-form").Submit();

        await Assert.That(screen.Find(".page-tree a").TextContent).IsEqualTo("Meeting notes");
        await Assert.That(screen.Find("#new-page-title").GetAttribute("value")).IsEqualTo("");
    }

    [Test]
    public async Task Creating_a_page_without_a_title_shows_why()
    {
        using var context = new AppTestContext();
        var screen = context.Render<PagesPage>();

        screen.Find("#new-page-title-form").Submit();

        await Assert.That(screen.Find("[role=alert]").TextContent.Trim()).IsEqualTo("A page needs a title.");
    }

    [Test]
    public async Task The_tree_nests_pages_beneath_their_parents()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        await context.Pages.CreateAsync("Planting plan", garden.Id);
        await context.Pages.CreateAsync("Alarm codes");

        var screen = context.Render<PagesPage>();

        await Assert.That(screen.FindAll(".page-tree > ul > li > a").Select(link => link.TextContent)).IsEquivalentTo(["Alarm codes", "Garden"], CollectionOrdering.Matching);
        await Assert.That(screen.Find(".page-tree ul ul a").TextContent).IsEqualTo("Planting plan");
        await Assert.That(screen.Find(".page-tree ul ul a").GetAttribute("href")).StartsWith("pages/");
    }

    [Test]
    public async Task Dragging_a_page_onto_another_moves_it_inside()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan");
        var screen = context.Render<PagesPage>();

        Link(screen, "Planting plan").DragStart();
        Link(screen, "Garden").DragEnter();
        await Assert.That(Link(screen, "Garden").ClassList).Contains("over");
        Link(screen, "Garden").Drop();

        await Assert.That((await context.Pages.FindAsync(plan.Id))!.ParentId).IsEqualTo(garden.Id);
        await Assert.That(screen.Find(".page-tree ul ul a").TextContent).IsEqualTo("Planting plan");
        await Assert.That(screen.FindAll(".over")).IsEmpty();
    }

    [Test]
    public async Task Dragging_a_page_onto_the_top_level_line_moves_it_out()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        var screen = context.Render<PagesPage>();
        await Assert.That(screen.FindAll(".drop-top")).IsEmpty();

        Link(screen, "Planting plan").DragStart();
        screen.Find(".drop-top").Drop();

        await Assert.That((await context.Pages.FindAsync(plan.Id))!.ParentId).IsNull();
        await Assert.That(screen.FindAll(".drop-top")).IsEmpty();
    }

    [Test]
    public async Task Dragging_a_page_onto_one_beneath_it_is_refused_and_says_why()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        await context.Pages.CreateAsync("Planting plan", garden.Id);
        var screen = context.Render<PagesPage>();

        Link(screen, "Garden").DragStart();
        Link(screen, "Planting plan").Drop();

        await Assert.That(screen.Find("[role=alert]").TextContent.Trim()).IsEqualTo("A page can't be moved into itself or a page beneath it.");
        await Assert.That((await context.Pages.FindAsync(garden.Id))!.ParentId).IsNull();
    }

    [Test]
    public async Task A_page_shows_its_title_in_a_field_with_its_breadcrumbs_and_the_pages_inside()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        await context.Pages.CreateAsync("Seeds", plan.Id);

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, plan.Id));

        await Assert.That(screen.Find("h1").TextContent.Trim()).IsEqualTo("Planting plan");
        await Assert.That(screen.Find("#page-title").GetAttribute("value")).IsEqualTo("Planting plan");
        await Assert.That(screen.FindAll(".breadcrumbs a").Select(link => link.TextContent)).IsEquivalentTo(["Pages", "Garden"], CollectionOrdering.Matching);
        await Assert.That(screen.FindAll(".page-tree a").Select(link => link.TextContent)).IsEquivalentTo(["Seeds"]);
    }

    [Test]
    public async Task Changing_the_title_renames_the_page()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Metting notes");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        screen.Find("#page-title").Change(" Meeting notes ");

        await Assert.That((await context.Pages.FindAsync(page.Id))!.Title).IsEqualTo("Meeting notes");
        await Assert.That(screen.Find("h1").TextContent.Trim()).IsEqualTo("Meeting notes");
        await Assert.That(screen.Find("#page-title").GetAttribute("value")).IsEqualTo("Meeting notes");
    }

    [Test]
    public async Task Clearing_the_title_says_why_and_keeps_the_old_one()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        screen.Find("#page-title").Change("");

        await Assert.That(screen.Find("[role=alert]").TextContent.Trim()).IsEqualTo("A page needs a title.");
        await Assert.That((await context.Pages.FindAsync(page.Id))!.Title).IsEqualTo("Notes");
    }

    [Test]
    public async Task A_title_that_conflicts_is_shown_with_a_way_to_reload()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        context.PageStore.ChangeElsewhere(page.Id);

        screen.Find("#page-title").Change("Journal");

        await Assert.That(screen.Find("[role=alert]").TextContent).Contains("changed somewhere else");
        screen.Find("[role=alert] button").Click();
        await Assert.That(screen.FindAll("[role=alert]")).IsEmpty();
        await Assert.That(screen.Find("#page-title").GetAttribute("value")).IsEqualTo("Notes");
    }

    [Test]
    public async Task The_move_list_offers_only_pages_that_would_not_create_a_cycle_and_moves_the_page()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        await context.Pages.CreateAsync("Seeds", plan.Id);
        var work = await context.Pages.CreateAsync("Work");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, plan.Id));

        var options = screen.FindAll("#page-parent option").Select(option => option.TextContent.Trim());
        await Assert.That(options).IsEquivalentTo(["Top level", "Garden", "Work"], CollectionOrdering.Matching);

        screen.Find("#page-parent").Change(work.Id.ToString());
        screen.Find("#page-parent").Closest("form")!.Submit();

        await Assert.That((await context.Pages.FindAsync(plan.Id))!.ParentId).IsEqualTo(work.Id);
        await Assert.That(screen.FindAll(".breadcrumbs a").Select(link => link.TextContent)).IsEquivalentTo(["Pages", "Work"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Adding_to_an_area_lists_the_page_on_the_area_page_and_removing_takes_it_out()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var page = await context.Pages.CreateAsync("Boiler manual");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        await Assert.That(screen.Find(".areas .field").TextContent).Contains("This page isn't in any area.");

        screen.Find("#page-area").Change(home.Id.ToString());
        screen.Find("#page-area").Closest("form")!.Submit();

        await Assert.That((await context.Pages.ListAreasAsync(page)).Select(pageArea => pageArea.Area.Name)).IsEquivalentTo(["Home"]);
        await Assert.That(screen.Find(".areas .field").TextContent).Contains("In Home.");
        await Assert.That(screen.Find("#page-area").GetAttribute("value")).IsEqualTo("");
        var areaPage = context.Render<AreaPage>(parameters => parameters.Add(p => p.Id, home.Id));
        await Assert.That(areaPage.Find("#area-pages-heading").TextContent).Contains("Pages");
        await Assert.That(areaPage.Find(".pages a").TextContent).IsEqualTo("Boiler manual");
        await Assert.That(areaPage.Find(".pages a").GetAttribute("href")).IsEqualTo($"pages/{page.Id}");

        screen.FindAll(".areas button").Single(button => button.TextContent.Trim() == "Remove from Home").Click();

        await Assert.That(await context.Pages.ListAreasAsync(page)).IsEmpty();
        await Assert.That(screen.Find(".areas .field").TextContent).Contains("This page isn't in any area.");
    }

    [Test]
    public async Task A_page_inside_an_added_page_names_the_area_it_is_in_through_it_and_offers_no_remove()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var work = await context.Areas.CreateAsync("Work");
        var house = await context.Pages.CreateAsync("House");
        await context.Pages.AddToAreaAsync(house, home.Id);
        var boiler = await context.Pages.CreateAsync("Boiler manual", house.Id);
        await context.Pages.AddToAreaAsync(boiler, work.Id);

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, boiler.Id));

        await Assert.That(screen.Find(".areas .field").TextContent).Contains("In Work, and in Home through a page it's inside.");
        await Assert.That(screen.FindAll(".areas button").Select(button => button.TextContent.Trim()))
            .IsEquivalentTo(["Add", "Remove from Work"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task An_area_without_pages_shows_no_pages_section()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");

        var areaPage = context.Render<AreaPage>(parameters => parameters.Add(p => p.Id, home.Id));

        await Assert.That(areaPage.FindAll("#area-pages-heading")).IsEmpty();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task A_page_leaves_out_an_archived_or_deleted_area_and_is_back_in_it_on_undo(bool delete)
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var page = await context.Pages.CreateAsync("Boiler manual");
        await context.Pages.AddToAreaAsync(page, home.Id);
        var undo = delete ? await context.Areas.DeleteAsync(home) : await context.Areas.ArchiveAsync(home);

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        await Assert.That(screen.Find(".areas .field").TextContent).Contains("This page isn't in any area.");

        await context.Areas.UndoAsync(undo);
        await Assert.That((await context.Pages.ListAreasAsync(page)).Select(pageArea => pageArea.Area.Name)).IsEquivalentTo(["Home"]);
    }

    [Test]
    public async Task Deleting_asks_first_names_the_pages_inside_and_undo_brings_them_back()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        await context.Pages.CreateAsync("Seeds", plan.Id);
        var layout = context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<PageView>(new Dictionary<string, object?> { ["Id"] = garden.Id })));

        layout.FindAll(".buttons button").Single(button => button.TextContent.Trim() == "Delete…").Click();
        await Assert.That(layout.Find("#confirm-delete-text").TextContent.Trim()).IsEqualTo("Move Garden and the 2 pages inside it to the trash?");
        layout.Find(".message button.danger").Click();

        await Assert.That(await context.Pages.GetTreeAsync()).IsEmpty();
        await Assert.That(context.CurrentUri).EndsWith("/pages");
        await Assert.That(layout.Find(".toast").TextContent).Contains("“Garden” moved to the trash");

        layout.Find(".toast-action").Click();

        await Assert.That(PageService.Flatten(await context.Pages.GetTreeAsync()).Count()).IsEqualTo(3);
    }

    [Test]
    public async Task Archiving_hides_the_page_and_an_undo_that_conflicts_says_so()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        var layout = context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<PageView>(new Dictionary<string, object?> { ["Id"] = page.Id })));

        layout.FindAll(".buttons button").Single(button => button.TextContent.Trim() == "Archive").Click();
        await Assert.That(await context.Pages.GetTreeAsync()).IsEmpty();
        context.PageStore.ChangeElsewhere(page.Id);

        layout.Find(".toast-action").Click();

        await Assert.That(layout.Find(".toast").TextContent).Contains("“Notes” was changed somewhere else, so it wasn't unarchived.");
        await Assert.That(await context.Pages.GetTreeAsync()).IsEmpty();
    }

    [Test]
    public async Task The_pages_inside_a_page_can_be_dragged_between_each_other_but_not_out_to_the_top_level()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        var seeds = await context.Pages.CreateAsync("Seeds", garden.Id);
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, garden.Id));

        Link(screen, "Seeds").DragStart();
        await Assert.That(screen.FindAll(".drop-top")).IsEmpty();
        Link(screen, "Planting plan").Drop();

        await Assert.That((await context.Pages.FindAsync(seeds.Id))!.ParentId).IsEqualTo(plan.Id);
        await Assert.That(screen.Find(".page-tree ul ul a").TextContent).IsEqualTo("Seeds");
    }

    [Test]
    public async Task A_page_inside_can_be_added_from_the_page()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, garden.Id));

        screen.Find("#sub-page-title").Change("Planting plan");
        screen.Find("#sub-page-title-form").Submit();

        await Assert.That(screen.Find(".page-tree a").TextContent).IsEqualTo("Planting plan");
    }

    [Test]
    public async Task A_new_page_takes_the_chosen_type_and_opens_with_its_template()
    {
        using var context = new AppTestContext();
        var screen = context.Render<PagesPage>();
        await Assert.That(screen.FindAll("#new-page-type option").Select(option => option.TextContent))
            .IsEquivalentTo(["Note", "Reference", "Meeting", "Journal", "Decision"], CollectionOrdering.Matching);

        screen.Find("#new-page-title").Change("Weekly catch-up");
        screen.Find("#new-page-type").Change(nameof(DocumentType.Meeting));
        screen.Find("#new-page-title-form").Submit();

        var page = (await context.Pages.GetTreeAsync()).Single().Page;
        await Assert.That(page.DocumentType).IsEqualTo(DocumentType.Meeting);
        await Assert.That((await context.Pages.GetContentAsync(page)).Json).IsEqualTo(DocumentSchema.Write(DocumentTemplates.For(DocumentType.Meeting)!));
    }

    [Test]
    public async Task A_page_inside_can_be_made_with_a_type()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, garden.Id));

        screen.Find("#sub-page-title").Change("Which shed");
        screen.Find("#sub-page-type").Change(nameof(DocumentType.Decision));
        screen.Find("#sub-page-title-form").Submit();

        var made = (await context.Pages.GetTreeAsync()).Single().Children.Single().Page;
        await Assert.That(made.DocumentType).IsEqualTo(DocumentType.Decision);
    }

    [Test]
    public async Task A_page_shows_its_type_and_setting_another_changes_the_label_but_not_the_content()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Boiler", type: DocumentType.Reference);
        var before = await context.Pages.GetContentAsync(page);
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        await Assert.That(screen.Find(".document-type").TextContent).IsEqualTo("Reference");

        screen.Find("#page-type").Change(nameof(DocumentType.Decision));
        screen.Find("#page-type").Closest("form")!.Submit();

        await Assert.That(screen.Find(".document-type").TextContent).IsEqualTo("Decision");
        await Assert.That((await context.Pages.FindAsync(page.Id))!.DocumentType).IsEqualTo(DocumentType.Decision);
        await Assert.That((await context.Pages.GetContentAsync(page)).Json).IsEqualTo(before.Json);
    }

    [Test]
    [Arguments(PageWidth.Readable, null)]
    [Arguments(PageWidth.Wide, "wide")]
    [Arguments(PageWidth.Full, "full")]
    public async Task Setting_the_width_saves_it_and_draws_the_content_that_wide(PageWidth width, string? editorClass)
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Timetable");
        if (width == PageWidth.Readable)
        {
            await context.Pages.SetWidthAsync(page, PageWidth.Full);
        }

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        screen.Find("#page-width").Change(width.ToString());
        screen.Find("#page-width").Closest("form")!.Submit();

        await Assert.That((await context.Pages.FindAsync(page.Id))!.Width).IsEqualTo(width);
        await Assert.That(screen.Find(".page").ClassList.Contains("wide")).IsEqualTo(width != PageWidth.Readable);
        var classes = screen.Find(".document-editor").ClassList;
        await Assert.That(classes.Contains("wide")).IsEqualTo(editorClass == "wide");
        await Assert.That(classes.Contains("full")).IsEqualTo(editorClass == "full");
    }

    [Test]
    public async Task An_unknown_or_archived_page_says_so()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        await context.Pages.ArchiveAsync(page);

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        await Assert.That(screen.Find("h1").TextContent.Trim()).IsEqualTo("Page not found");
    }

    private static AngleSharp.Dom.IElement Link<T>(IRenderedComponent<T> screen, string title) where T : Microsoft.AspNetCore.Components.IComponent =>
        screen.FindAll(".page-tree a").Single(link => link.TextContent == title);

    [Test]
    public async Task A_page_made_from_a_capture_shows_it_as_its_origin()
    {
        using var context = new AppTestContext();
        var capture = await context.Captures.CaptureAsync("Fence repair\nPosts are rotten.", "https://example.com/fencing");
        var page = await context.Captures.ProcessIntoPageAsync(capture, "Fence repair", null);
        var other = await context.Pages.CreateAsync("Made here");

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        var origin = screen.Find("#origin-heading").ParentElement!;
        await Assert.That(origin.QuerySelector(".text")!.TextContent).IsEqualTo("Fence repair\nPosts are rotten.");
        await Assert.That(origin.QuerySelector("a")!.GetAttribute("href")).IsEqualTo("https://example.com/fencing");

        var plain = context.Render<PageView>(parameters => parameters.Add(p => p.Id, other.Id));
        await Assert.That(plain.FindAll("#origin-heading")).IsEmpty();
    }
}
