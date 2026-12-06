using Avysen.Core.Areas;
using Avysen.UI.Components;
using Bunit;

namespace Avysen.UI.Tests.Components;

public class PageTests
{
    [Test]
    public async Task A_page_can_be_wide()
    {
        using var context = new BunitContext();

        var narrow = context.Render<Page>(parameters => parameters.AddChildContent("<p>Content</p>"));
        var wide = context.Render<Page>(parameters => parameters.Add(p => p.Wide, true));

        await Assert.That(narrow.Find(".page p").TextContent).IsEqualTo("Content");
        await Assert.That(narrow.FindAll(".wide")).IsEmpty();
        await Assert.That(wide.FindAll(".page.wide")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task A_header_has_a_heading_that_can_take_focus_and_only_the_parts_it_is_given()
    {
        using var context = new BunitContext();

        var header = context.Render<PageHeader>(parameters => parameters.Add(p => p.Title, "Today"));

        await Assert.That(header.Find("h1").TextContent).IsEqualTo("Today");
        await Assert.That(header.Find("h1").GetAttribute("tabindex")).IsEqualTo("-1");
        await Assert.That(header.Find("header").Children.Length).IsEqualTo(1);
    }

    [Test]
    public async Task A_header_shows_its_summary_breadcrumbs_and_margin()
    {
        using var context = new BunitContext();

        var header = context.Render<PageHeader>(parameters => parameters.Add(p => p.Title, "Garden")
            .Add(p => p.Summary, "3 open tasks").Add(p => p.Breadcrumbs, "<a href=\"areas\">Areas</a>").Add(p => p.Margin, "6 December"));

        await Assert.That(header.Find(".summary").TextContent).IsEqualTo("3 open tasks");
        await Assert.That(header.Find("nav[aria-label=Breadcrumbs] a").TextContent).IsEqualTo("Areas");
        await Assert.That(header.Find(".margin").TextContent).IsEqualTo("6 December");
    }

    [Test]
    public async Task A_section_is_named_by_its_heading()
    {
        using var context = new BunitContext();

        var section = context.Render<Section>(parameters => parameters.Add(p => p.Heading, "Overdue").Add(p => p.Count, 2).AddChildContent("<p>Content</p>"));

        var heading = section.Find("h2");
        await Assert.That(section.Find("section").GetAttribute("aria-labelledby")).IsEqualTo(heading.Id);
        await Assert.That(System.Text.RegularExpressions.Regex.Replace(heading.TextContent.Trim(), @"\s+", " ")).IsEqualTo("Overdue 2");
        await Assert.That(section.Find(".count").TextContent).IsEqualTo("2");
        await Assert.That(section.FindAll(".heading-in-margin")).IsEmpty();
    }

    [Test]
    public async Task A_section_can_have_its_heading_in_the_margin_under_an_id_of_its_own()
    {
        using var context = new BunitContext();

        var section = context.Render<Section>(parameters => parameters.Add(p => p.Heading, "Backups").Add(p => p.HeadingInMargin, true).Add(p => p.Id, "backups-heading"));

        await Assert.That(section.FindAll("section.heading-in-margin > h2#backups-heading")).Count().IsEqualTo(1);
        await Assert.That(section.FindAll(".count")).IsEmpty();
    }

    [Test]
    [Arguments(false, "ul")]
    [Arguments(true, "ol")]
    public async Task A_list_can_be_ordered(bool ordered, string element)
    {
        using var context = new BunitContext();

        var list = context.Render<MarginList>(parameters => parameters.Add(p => p.Ordered, ordered).AddUnmatched("class", "task-list")
            .AddChildContent<MarginRow>(row => row.AddChildContent("A thought")));

        await Assert.That(list.FindAll($"{element}.margin-list.task-list > li")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task A_row_reads_as_ring_then_content_then_margin_then_actions()
    {
        using var context = new BunitContext();

        var row = context.Render<MarginRow>(parameters => parameters
            .Add(p => p.Margin, "14:00").Add(p => p.Ring, "○").Add(p => p.Actions, "Snooze").Add(p => p.Below, "Tomorrow")
            .AddUnmatched("class", "task-row").AddChildContent("Call the bank"));

        await Assert.That(row.Find("li").ClassName).IsEqualTo("margin-row task-row");
        await Assert.That(row.Find("li").Children.Select(part => part.TextContent)).IsEquivalentTo(
            ["○", "Call the bank", "14:00", "Snooze", "Tomorrow"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_row_has_only_the_parts_it_is_given()
    {
        using var context = new BunitContext();

        var row = context.Render<MarginRow>(parameters => parameters.AddChildContent("A thought"));

        await Assert.That(row.Find("li").Children.Length).IsEqualTo(1);
    }

    [Test]
    public async Task An_area_is_named_and_its_colour_is_decoration()
    {
        using var context = new BunitContext();

        foreach (var colour in Enum.GetValues<AreaColour>())
        {
            var area = context.Render<AreaMarker>(parameters => parameters.Add(p => p.Colour, colour).Add(p => p.Name, "Garden"));

            await Assert.That(area.Find(".area").ClassList).Contains("area-colour-" + colour.ToString().ToLowerInvariant());
            await Assert.That(area.Find(".area").TextContent).IsEqualTo("Garden");
            await Assert.That(area.Find(".marker").GetAttribute("aria-hidden")).IsEqualTo("true");
        }
    }
}
