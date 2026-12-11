using System.Text;
using Avysen.Core.Areas;
using Avysen.Core.Pages;
using Avysen.Core.Tests.Areas;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace Avysen.Core.Tests.Pages;

/// <summary>Links between pages and to Areas (#149): finding targets, showing them as they are now, and backlinks.</summary>
public class PageLinkTests
{
    private readonly MemoryPageStore _store = new();
    private readonly MemoryAreaStore _areaStore = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero));
    private readonly PageService _pages;
    private readonly AreaService _areas;

    public PageLinkTests()
    {
        _pages = new PageService(_store, _areaStore, _time);
        _areas = new AreaService(_areaStore, _time);
    }

    [Test]
    public async Task Finding_targets_matches_pages_and_areas_by_title_ignoring_case_with_those_that_start_with_it_first()
    {
        await _pages.CreateAsync("Planting plan");
        await _pages.CreateAsync("Spring planting");
        await _areas.CreateAsync("Plants");
        await _pages.CreateAsync("Boiler");

        var found = await _pages.FindLinkTargetsAsync("PLANT");

        await Assert.That(found.Select(target => (target.Title, target.Kind))).IsEquivalentTo(
            [("Planting plan", RecordKind.Page), ("Plants", RecordKind.Area), ("Spring planting", RecordKind.Page)], CollectionOrdering.Matching);
        await Assert.That(found.All(target => target.State == LinkTargetState.Live)).IsTrue();
    }

    [Test]
    public async Task Finding_targets_leaves_out_the_page_itself_and_anything_archived_or_deleted()
    {
        var notes = await _pages.CreateAsync("Garden notes");
        var old = await _pages.CreateAsync("Garden 2025");
        await _pages.ArchiveAsync(old);
        var area = await _areas.CreateAsync("Garden");
        await _areas.DeleteAsync(area);
        await _pages.CreateAsync("Garden plan");

        var found = await _pages.FindLinkTargetsAsync("garden", notes.Id);

        await Assert.That(found.Select(target => target.Title)).IsEquivalentTo(["Garden plan"]);
    }

    [Test]
    public async Task Finding_with_nothing_typed_lists_everything_by_title_up_to_the_limit()
    {
        for (var i = 1; i <= PageService.LinkTargetLimit + 5; i++)
        {
            await _pages.CreateAsync($"Page {i}");
        }

        var found = await _pages.FindLinkTargetsAsync("  ");

        await Assert.That(found.Count).IsEqualTo(PageService.LinkTargetLimit);
        await Assert.That(found[0].Title).IsEqualTo("Page 1");
        await Assert.That(found[1].Title).IsEqualTo("Page 2");
    }

    [Test]
    public async Task Describing_targets_gives_their_current_titles_and_says_what_has_become_of_them()
    {
        var garden = await _pages.CreateAsync("Garden");
        await _pages.RenameAsync(garden, "Garden plans");
        var archived = await _pages.CreateAsync("Old notes");
        await _pages.ArchiveAsync(archived);
        var home = await _areas.CreateAsync("Home");
        await _areas.DeleteAsync(home);
        var gone = Guid.CreateVersion7();
        var task = Guid.CreateVersion7();

        var described = await _pages.DescribeLinkTargetsAsync(
            [(RecordKind.Page, garden.Id), (RecordKind.Page, archived.Id), (RecordKind.Area, home.Id), (RecordKind.Page, gone), (RecordKind.Task, task), (RecordKind.Page, garden.Id)]);

        await Assert.That(described).IsEquivalentTo(
            [
                new LinkTarget(RecordKind.Page, garden.Id, "Garden plans", LinkTargetState.Live),
                new LinkTarget(RecordKind.Page, archived.Id, "Old notes", LinkTargetState.Archived),
                new LinkTarget(RecordKind.Area, home.Id, "Home", LinkTargetState.Deleted),
                new LinkTarget(RecordKind.Page, gone, "", LinkTargetState.Missing),
            ],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task Backlinks_are_the_live_pages_that_link_here_by_title_and_never_the_page_itself()
    {
        var garden = await _pages.CreateAsync("Garden");
        var plan = await _pages.CreateAsync("Planting plan");
        var diary = await _pages.CreateAsync("Diary");
        var archived = await _pages.CreateAsync("Archived notes");
        foreach (var source in new[] { plan, diary, archived, garden })
        {
            await SaveLinkingToAsync(source, garden);
        }

        await _pages.ArchiveAsync(archived);

        var backlinks = await _pages.GetBacklinksAsync(garden);

        await Assert.That(backlinks.Select(page => page.Title)).IsEquivalentTo(["Diary", "Planting plan"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Removing_a_link_removes_the_backlink_and_never_changes_the_target()
    {
        var garden = await _pages.CreateAsync("Garden");
        var plan = await _pages.CreateAsync("Planting plan");
        await SaveLinkingToAsync(plan, garden);
        var before = (await _pages.FindAsync(garden.Id))!;

        var content = await _pages.GetContentAsync(plan);
        await _pages.SaveContentAsync(content, Encoding.UTF8.GetBytes("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"No links now"}]}]}"""));

        await Assert.That(await _pages.GetBacklinksAsync(garden)).IsEmpty();
        var after = (await _pages.FindAsync(garden.Id))!;
        await Assert.That((after.Title, after.Revision, after.IsArchived, after.DeletedAt)).IsEqualTo((before.Title, before.Revision, before.IsArchived, before.DeletedAt));
    }

    private async Task SaveLinkingToAsync(LibraryPage source, LibraryPage target)
    {
        var content = await _pages.GetContentAsync(source);
        await _pages.SaveContentAsync(content, Encoding.UTF8.GetBytes(
            $$$"""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"See "},{"type":"recordLink","attrs":{"kind":"page","id":"{{{target.Id}}}"}}]}]}"""));
    }
}
