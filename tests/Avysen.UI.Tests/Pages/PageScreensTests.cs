using Avysen.Core.Pages;
using Avysen.UI.Areas;
using Avysen.UI.Pages;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Assertions.Enums;

namespace Avysen.UI.Tests.Pages;

public class PageScreensTests
{
    [Test]
    public async Task A_page_shows_its_title_in_a_field_with_its_breadcrumbs()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan", garden.Id);
        await context.Pages.CreateAsync("Seeds", plan.Id);

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, plan.Id));

        await Assert.That(screen.Find("h1").TextContent.Trim()).IsEqualTo("Planting plan");
        await Assert.That(screen.Find("#page-title").GetAttribute("value")).IsEqualTo("Planting plan");
        await Assert.That(screen.FindAll(".breadcrumbs a").Select(link => link.TextContent)).IsEquivalentTo(["Pages", "Garden"], CollectionOrdering.Matching);
        await Assert.That(screen.FindAll("h2").Select(heading => heading.TextContent.Trim())).DoesNotContain("Pages inside").And.DoesNotContain("Manage");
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
    public async Task Clearing_the_title_makes_the_page_untitled_again()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        screen.Find("#page-title").Change("");

        await Assert.That((await context.Pages.FindAsync(page.Id))!.Title).IsEqualTo("");
        await Assert.That(screen.FindAll("[role=alert]")).IsEmpty();
        await Assert.That(screen.Find("h1").TextContent.Trim()).IsEqualTo("Untitled");
        await Assert.That(screen.Find("#page-title").GetAttribute("value")).IsEqualTo("");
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
    public async Task Under_the_title_the_areas_the_page_is_in_are_links_then_how_it_is_saved()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var work = await context.Areas.CreateAsync("Work");
        var page = await context.Pages.CreateAsync("Boiler manual");
        await context.Pages.AddToAreaAsync(page, work.Id);
        await context.Pages.AddToAreaAsync(page, home.Id);

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        var facts = screen.FindAll(".page-header .summary .fact");
        await Assert.That(facts.Select(fact => fact.TextContent.Trim())).IsEquivalentTo(["Home", "Work", "Saved"], CollectionOrdering.Matching);
        await Assert.That(facts.Take(2).Select(fact => fact.QuerySelector("a")!.GetAttribute("href")!)).IsEquivalentTo([$"areas/{home.Id}", $"areas/{work.Id}"], CollectionOrdering.Matching);
        await Assert.That(facts[2].GetAttribute("role")).IsEqualTo("status");
        await Assert.That(screen.FindAll(".document-type")).IsEmpty();
    }

    [Test]
    public async Task A_page_in_no_area_shows_only_how_it_is_saved()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Boiler manual");

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        await Assert.That(screen.FindAll(".page-header .summary .fact").Select(fact => fact.TextContent.Trim())).IsEquivalentTo(["Saved"]);
    }

    [Test]
    public async Task A_page_inside_an_added_page_links_the_area_it_is_in_through_it_and_changes_follow_the_area()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var work = await context.Areas.CreateAsync("Work");
        var house = await context.Pages.CreateAsync("House");
        await context.Pages.AddToAreaAsync(house, home.Id);
        var boiler = await context.Pages.CreateAsync("Boiler manual", house.Id);
        await context.Pages.AddToAreaAsync(boiler, work.Id);
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, boiler.Id));
        await Assert.That(screen.FindAll(".summary .fact a").Select(link => link.TextContent)).IsEquivalentTo(["Home", "Work"], CollectionOrdering.Matching);

        await screen.InvokeAsync(() => context.Services.GetRequiredService<AreaActions>().RemovePageAsync(house, home.Id));

        await Assert.That(screen.FindAll(".summary .fact a").Select(link => link.TextContent)).IsEquivalentTo(["Work"]);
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
        await Assert.That(screen.FindAll(".summary .fact a")).IsEmpty();

        await context.Areas.UndoAsync(undo);
        await Assert.That((await context.Pages.ListAreasAsync(page)).Select(pageArea => pageArea.Area.Name)).IsEquivalentTo(["Home"]);
    }

    [Test]
    public async Task A_long_area_name_is_a_link_that_can_wrap()
    {
        using var context = new AppTestContext();
        var longName = new string('x', 120);
        var area = await context.Areas.CreateAsync(longName);
        var page = await context.Pages.CreateAsync("Boiler manual");
        await context.Pages.AddToAreaAsync(page, area.Id);

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        await Assert.That(screen.Find(".summary .fact a").TextContent).IsEqualTo(longName);
    }

    [Test]
    public async Task The_manage_and_pages_inside_sections_are_gone()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        await context.Pages.CreateAsync("Planting plan", garden.Id);
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, garden.Id));

        await Assert.That(screen.FindAll("#sub-page-title, #page-width, #page-type, #page-area, #page-parent, .page-tree")).IsEmpty();
        await Assert.That(screen.FindAll("button").Select(button => button.TextContent.Trim()))
            .DoesNotContain("Archive").And.DoesNotContain("Delete…").And.DoesNotContain("Export to Markdown…");
    }

    [Test]
    [Arguments(PageWidth.Readable, PageWidth.Wide, "Wide", null)]
    [Arguments(PageWidth.Wide, PageWidth.Full, "Full width", "full")]
    [Arguments(PageWidth.Full, PageWidth.Readable, "Readable", null)]
    public async Task The_width_button_says_the_width_and_changes_it_to_the_next(PageWidth from, PageWidth to, string label, string? editorClass)
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Timetable");
        await context.Pages.SetWidthAsync(page, from);
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var button = screen.Find(".summary-line button");
        await Assert.That(button.GetAttribute("aria-label")).IsEqualTo($"Page width: {PageLabels.Of(from)}. Change it");
        await Assert.That(button.TextContent.Trim()).IsEqualTo(PageLabels.Of(from));

        button.Click();

        await Assert.That((await context.Pages.FindAsync(page.Id))!.Width).IsEqualTo(to);
        button = screen.Find(".summary-line button");
        await Assert.That(button.TextContent.Trim()).IsEqualTo(label);
        await Assert.That(button.GetAttribute("aria-label")).IsEqualTo($"Page width: {label}. Change it");
        await Assert.That(screen.Find(".page").ClassList.Contains("wide")).IsEqualTo(to != PageWidth.Readable);
        var classes = screen.Find(".document-editor").ClassList;
        await Assert.That(classes.Contains("wide")).IsEqualTo(to == PageWidth.Wide);
        await Assert.That(classes.Contains("full")).IsEqualTo(to == PageWidth.Full);
    }

    [Test]
    public async Task A_width_change_that_conflicts_is_shown_with_a_way_to_reload()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Timetable");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        context.PageStore.ChangeElsewhere(page.Id);

        screen.Find(".summary-line button").Click();

        await Assert.That(screen.Find("[role=alert]").TextContent).Contains("changed somewhere else");
        await Assert.That((await context.Pages.FindAsync(page.Id))!.Width).IsEqualTo(PageWidth.Readable);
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
