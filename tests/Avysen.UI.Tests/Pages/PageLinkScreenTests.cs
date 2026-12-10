using System.Text;
using Avysen.Core.Areas;
using Avysen.Core.Pages;
using Avysen.UI.Pages;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Assertions.Enums;

namespace Avysen.UI.Tests.Pages;

/// <summary>Links and backlinks on a page (#149).</summary>
public class PageLinkScreenTests
{
    [Test]
    public async Task The_editor_opens_with_the_current_titles_of_what_the_page_links_to_and_the_picker_on()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        var garden = await context.Pages.CreateAsync("Garden");
        var home = await context.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        await SaveAsync(context, page, Link("page", garden.Id), Link("area", home.Id));
        await context.Pages.RenameAsync(garden, "Garden plans");

        context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        var options = context.Editor.Mounts.Invocations["mount"].Single().Arguments[1]!;
        var targets = (IEnumerable<EditorLinkTarget>)options.GetType().GetProperty("linkTargets")!.GetValue(options)!;
        await Assert.That(targets).IsEquivalentTo(
            [new EditorLinkTarget("page", garden.Id.ToString(), "Garden plans", "live"), new EditorLinkTarget("area", home.Id.ToString(), "Home", "live")],
            CollectionOrdering.Any);
        await Assert.That((bool)options.GetType().GetProperty("links")!.GetValue(options)!).IsTrue();
    }

    [Test]
    public async Task The_picker_finds_pages_and_areas_but_not_the_page_itself()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Garden notes");
        var plan = await context.Pages.CreateAsync("Garden plan");
        var area = await context.Services.GetRequiredService<AreaService>().CreateAsync("Garden");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var editor = screen.FindComponent<DocumentEditor>().Instance;

        var found = await editor.FindLinkTargetsFor("garden");

        await Assert.That(found).IsEquivalentTo(
            [new EditorLinkTarget("area", area.Id.ToString(), "Garden", "live"), new EditorLinkTarget("page", plan.Id.ToString(), "Garden plan", "live")],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_link_the_editor_was_not_told_of_is_described_and_anything_but_a_page_or_area_is_not()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        var garden = await context.Pages.CreateAsync("Garden");
        await context.Pages.ArchiveAsync(garden);
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var editor = screen.FindComponent<DocumentEditor>().Instance;

        await Assert.That(await editor.DescribeLinkTargetFor("page", garden.Id.ToString()))
            .IsEqualTo(new EditorLinkTarget("page", garden.Id.ToString(), "Garden", "archived"));
        await Assert.That(await editor.DescribeLinkTargetFor("task", garden.Id.ToString())).IsNull();
        await Assert.That(await editor.DescribeLinkTargetFor("page", "not an id")).IsNull();
    }

    [Test]
    public async Task The_page_lists_the_pages_that_link_to_it_and_shows_no_section_when_none_do()
    {
        using var context = new AppTestContext();
        var garden = await context.Pages.CreateAsync("Garden");
        var plan = await context.Pages.CreateAsync("Planting plan");
        var diary = await context.Pages.CreateAsync("Diary");
        await SaveAsync(context, plan, Link("page", garden.Id));
        await SaveAsync(context, diary, Link("page", garden.Id));

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, garden.Id));
        var unlinked = context.Render<PageView>(parameters => parameters.Add(p => p.Id, diary.Id));

        await Assert.That(screen.Find("#backlinks-heading").TextContent).Contains("Linked from");
        await Assert.That(screen.FindAll(".backlinks a").Select(link => (link.TextContent, link.GetAttribute("href") ?? "")))
            .IsEquivalentTo([("Diary", $"pages/{diary.Id}"), ("Planting plan", $"pages/{plan.Id}")], CollectionOrdering.Matching);
        await Assert.That(unlinked.FindAll("#backlinks-heading")).IsEmpty();
    }

    private static string Link(string kind, Guid id) => $$$"""{"type":"recordLink","attrs":{"kind":"{{{kind}}}","id":"{{{id}}}"}}""";

    private static async Task SaveAsync(AppTestContext context, LibraryPage page, params string[] links) =>
        await context.Pages.SaveContentAsync(await context.Pages.GetContentAsync(page), Encoding.UTF8.GetBytes(
            $$$"""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"See "},{{{string.Join(",", links)}}}]}]}"""));
}
