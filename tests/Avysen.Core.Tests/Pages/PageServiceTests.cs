using Avysen.Core.Areas;
using Avysen.Core.Pages;
using Avysen.Core.Records;
using Avysen.Core.Tests.Areas;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace Avysen.Core.Tests.Pages;

public class PageServiceTests
{
    private readonly MemoryPageStore _store = new();
    private readonly MemoryAreaStore _areaStore = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero));
    private readonly PageService _pages;
    private readonly AreaService _areas;

    public PageServiceTests()
    {
        _pages = new PageService(_store, _areaStore, _time);
        _areas = new AreaService(_areaStore, _time);
    }

    [Test]
    public async Task Creating_a_page_trims_its_title_and_starts_as_a_readable_note()
    {
        var page = await _pages.CreateAsync("  Meeting notes  ");

        await Assert.That(page.Title).IsEqualTo("Meeting notes");
        await Assert.That(page.ParentId).IsNull();
        await Assert.That(page.AreaId).IsNull();
        await Assert.That(page.DocumentType).IsEqualTo(DocumentType.Note);
        await Assert.That(page.Width).IsEqualTo(PageWidth.Readable);
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task A_page_needs_a_title(string title)
    {
        await Assert.That(() => _pages.CreateAsync(title)).Throws<RuleException>().WithMessage("A page needs a title.");
    }

    [Test]
    public async Task A_title_longer_than_the_limit_is_refused()
    {
        await Assert.That(() => _pages.CreateAsync(new string('a', LibraryPage.TitleMaxLength + 1))).Throws<RuleException>();
    }

    [Test]
    public async Task A_page_made_inside_another_is_about_the_same_area()
    {
        var home = await _areas.CreateAsync("Home");
        var garden = await _pages.CreateAsync("Garden");
        await _pages.SetAreaAsync(garden, home.Id);

        var plan = await _pages.CreateAsync("Planting plan", garden.Id);

        await Assert.That(plan.ParentId).IsEqualTo(garden.Id);
        await Assert.That(plan.AreaId).IsEqualTo(home.Id);
    }

    [Test]
    public async Task A_page_inside_another_needs_a_live_parent()
    {
        var garden = await _pages.CreateAsync("Garden");
        await _pages.ArchiveAsync(garden);

        await Assert.That(() => _pages.CreateAsync("Planting plan", garden.Id)).Throws<RuleException>();
    }

    [Test]
    public async Task The_tree_nests_pages_and_sorts_each_level_by_title_in_natural_order()
    {
        var work = await _pages.CreateAsync("work");
        await _pages.CreateAsync("Home");
        await _pages.CreateAsync("Sprint 10", work.Id);
        await _pages.CreateAsync("Sprint 2", work.Id);

        var tree = await _pages.GetTreeAsync();

        await Assert.That(tree.Select(node => node.Page.Title)).IsEquivalentTo(["Home", "work"], CollectionOrdering.Matching);
        await Assert.That(tree[1].Children.Select(node => node.Page.Title)).IsEquivalentTo(["Sprint 2", "Sprint 10"], CollectionOrdering.Matching);
        await Assert.That(tree[1].Children[0].Depth).IsEqualTo(1);
    }

    [Test]
    public async Task Ancestors_run_from_the_top_level_down()
    {
        var garden = await _pages.CreateAsync("Garden");
        var plan = await _pages.CreateAsync("Planting plan", garden.Id);
        var seeds = await _pages.CreateAsync("Seeds", plan.Id);

        var ancestors = PageService.AncestorsOf(seeds.Id, await _pages.GetTreeAsync());

        await Assert.That(ancestors.Select(page => page.Title)).IsEquivalentTo(["Garden", "Planting plan"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Renaming_changes_the_title()
    {
        var page = await _pages.CreateAsync("Metting notes");

        await _pages.RenameAsync(page, "Meeting notes");

        await Assert.That((await _pages.FindAsync(page.Id))!.Title).IsEqualTo("Meeting notes");
    }

    [Test]
    public async Task A_conflicting_rename_is_refused_and_the_title_goes_back()
    {
        var page = await _pages.CreateAsync("Notes");
        _store.ChangeElsewhere(page.Id);

        await Assert.That(() => _pages.RenameAsync(page, "Journal")).Throws<RecordConflictException>();
        await Assert.That(page.Title).IsEqualTo("Notes");
    }

    [Test]
    public async Task Moving_puts_a_page_inside_another_or_back_at_the_top_level()
    {
        var garden = await _pages.CreateAsync("Garden");
        var plan = await _pages.CreateAsync("Planting plan");

        await _pages.MoveAsync(plan, garden.Id);
        await Assert.That((await _pages.FindAsync(plan.Id))!.ParentId).IsEqualTo(garden.Id);

        await _pages.MoveAsync(plan, null);
        await Assert.That((await _pages.FindAsync(plan.Id))!.ParentId).IsNull();
    }

    [Test]
    public async Task A_page_cannot_move_into_itself_or_a_page_beneath_it()
    {
        var garden = await _pages.CreateAsync("Garden");
        var plan = await _pages.CreateAsync("Planting plan", garden.Id);
        var seeds = await _pages.CreateAsync("Seeds", plan.Id);

        await Assert.That(() => _pages.MoveAsync(garden, garden.Id)).Throws<RuleException>();
        await Assert.That(() => _pages.MoveAsync(garden, seeds.Id)).Throws<RuleException>()
            .WithMessage("A page can't be moved into itself or a page beneath it.");
        await Assert.That(garden.ParentId).IsNull();
        await Assert.That((await _pages.FindAsync(garden.Id))!.ParentId).IsNull();
    }

    [Test]
    public async Task A_page_cannot_move_into_one_that_is_gone()
    {
        var garden = await _pages.CreateAsync("Garden");
        var plan = await _pages.CreateAsync("Planting plan");
        await _pages.DeleteAsync(garden);

        await Assert.That(() => _pages.MoveAsync(plan, garden.Id)).Throws<RuleException>();
    }

    [Test]
    public async Task The_move_targets_leave_out_the_page_and_those_beneath_it()
    {
        var garden = await _pages.CreateAsync("Garden");
        var plan = await _pages.CreateAsync("Planting plan", garden.Id);
        await _pages.CreateAsync("Seeds", plan.Id);
        await _pages.CreateAsync("Work");

        var targets = await _pages.GetMoveTargetsAsync(plan);

        await Assert.That(targets.Select(node => node.Page.Title)).IsEquivalentTo(["Garden", "Work"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Setting_the_area_needs_a_live_area_and_none_clears_it()
    {
        var home = await _areas.CreateAsync("Home");
        var old = await _areas.CreateAsync("Old job");
        await _areas.ArchiveAsync(old);
        var page = await _pages.CreateAsync("Notes");

        await Assert.That(() => _pages.SetAreaAsync(page, old.Id)).Throws<RuleException>();
        await _pages.SetAreaAsync(page, home.Id);
        await Assert.That((await _pages.FindAsync(page.Id))!.AreaId).IsEqualTo(home.Id);

        await _pages.SetAreaAsync(page, null);
        await Assert.That((await _pages.FindAsync(page.Id))!.AreaId).IsNull();
    }

    [Test]
    public async Task Archiving_or_deleting_an_area_leaves_its_pages_as_they_are()
    {
        var home = await _areas.CreateAsync("Home");
        var work = await _areas.CreateAsync("Work");
        var page = await _pages.CreateAsync("Boiler manual");
        await _pages.SetAreaAsync(page, home.Id);
        var other = await _pages.CreateAsync("Handbook");
        await _pages.SetAreaAsync(other, work.Id);
        var before = (await _pages.FindAsync(page.Id))!.Revision;

        await _areas.ArchiveAsync(home);
        await _areas.DeleteAsync(work);

        var after = (await _pages.FindAsync(page.Id))!;
        await Assert.That(after.AreaId).IsEqualTo(home.Id);
        await Assert.That(after.Revision).IsEqualTo(before);
        await Assert.That((await _pages.GetTreeAsync()).Count).IsEqualTo(2);
    }

    [Test]
    public async Task A_page_keeps_its_hidden_area_when_it_is_set_to_the_same_one()
    {
        var home = await _areas.CreateAsync("Home");
        var page = await _pages.CreateAsync("Boiler manual");
        await _pages.SetAreaAsync(page, home.Id);
        await _areas.ArchiveAsync(home);

        await Assert.That(() => _pages.SetAreaAsync(page, home.Id)).ThrowsNothing();
    }

    [Test]
    public async Task The_pages_about_an_area_are_listed_by_title()
    {
        var home = await _areas.CreateAsync("Home");
        foreach (var title in new[] { "Boiler manual", "Alarm codes" })
        {
            await _pages.SetAreaAsync(await _pages.CreateAsync(title), home.Id);
        }

        await _pages.CreateAsync("Elsewhere");

        var listed = await _pages.ListForAreaAsync(home.Id);

        await Assert.That(listed.Select(page => page.Title)).IsEquivalentTo(["Alarm codes", "Boiler manual"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Deleting_moves_the_page_and_those_beneath_it_to_the_trash_and_undo_brings_back_exactly_those()
    {
        var garden = await _pages.CreateAsync("Garden");
        var plan = await _pages.CreateAsync("Planting plan", garden.Id);
        var seeds = await _pages.CreateAsync("Seeds", plan.Id);
        var gone = await _pages.CreateAsync("Old list", garden.Id);
        await _pages.DeleteAsync(gone);
        _time.Advance(TimeSpan.FromMinutes(1));

        var undo = await _pages.DeleteAsync(garden);

        await Assert.That(await _pages.GetTreeAsync()).IsEmpty();
        await Assert.That(undo.Pages.Select(page => page.Id)).IsEquivalentTo([garden.Id, plan.Id, seeds.Id], CollectionOrdering.Any);
        await Assert.That((await _pages.FindAsync(seeds.Id))!.DeletedAt).IsEqualTo(_time.GetUtcNow());

        await _pages.UndoAsync(undo);

        var restored = PageService.Flatten(await _pages.GetTreeAsync()).Select(node => node.Page.Title);
        await Assert.That(restored).IsEquivalentTo(["Garden", "Planting plan", "Seeds"], CollectionOrdering.Matching);
        await Assert.That((await _pages.FindAsync(gone.Id))!.IsDeleted).IsTrue();
    }

    [Test]
    public async Task Archiving_hides_the_page_and_those_beneath_it_and_undo_brings_them_back()
    {
        var garden = await _pages.CreateAsync("Garden");
        await _pages.CreateAsync("Planting plan", garden.Id);

        var undo = await _pages.ArchiveAsync(garden);
        await Assert.That(await _pages.GetTreeAsync()).IsEmpty();

        await _pages.UndoAsync(undo);
        await Assert.That(PageService.Flatten(await _pages.GetTreeAsync()).Count()).IsEqualTo(2);
    }

    [Test]
    public async Task An_undo_after_a_change_elsewhere_is_refused_and_changes_nothing()
    {
        var garden = await _pages.CreateAsync("Garden");
        var plan = await _pages.CreateAsync("Planting plan", garden.Id);
        var undo = await _pages.DeleteAsync(garden);
        _store.ChangeElsewhere(plan.Id);

        await Assert.That(() => _pages.UndoAsync(undo)).Throws<RecordConflictException>();
        await Assert.That((await _pages.FindAsync(garden.Id))!.IsDeleted).IsTrue();
    }

    [Test]
    public async Task A_delete_that_conflicts_changes_nothing_and_the_page_is_as_it_was()
    {
        var garden = await _pages.CreateAsync("Garden");
        await _pages.CreateAsync("Planting plan", garden.Id);
        _store.ChangeElsewhere(garden.Id);

        await Assert.That(() => _pages.DeleteAsync(garden)).Throws<RecordConflictException>();
        await Assert.That(garden.DeletedAt).IsNull();
        await Assert.That(_store.All.All(page => page.DeletedAt is null)).IsTrue();
    }

    [Test]
    public async Task A_page_whose_parent_is_gone_shows_at_the_top_level()
    {
        var garden = await _pages.CreateAsync("Garden");
        var plan = await _pages.CreateAsync("Planting plan", garden.Id);
        var undo = await _pages.ArchiveAsync(garden);
        // Bring back only the page beneath.
        await _pages.UndoAsync(undo with { Pages = undo.Pages.Where(page => page.Id == plan.Id).ToList() });

        await Assert.That((await _pages.GetTreeAsync()).Select(node => node.Page.Title)).IsEquivalentTo(["Planting plan"]);
    }

    [Test]
    public async Task A_new_page_of_a_type_opens_with_its_template()
    {
        var page = await _pages.CreateAsync("Weekly catch-up", type: DocumentType.Meeting);

        await Assert.That(page.DocumentType).IsEqualTo(DocumentType.Meeting);
        var content = await _pages.GetContentAsync(page);
        await Assert.That(content.Revision).IsEqualTo(1);
        await Assert.That(content.Json).IsEqualTo(DocumentSchema.Write(DocumentTemplates.For(DocumentType.Meeting)!));
    }

    [Test]
    public async Task A_new_note_is_empty_and_has_no_stored_content()
    {
        var page = await _pages.CreateAsync("Thoughts", type: DocumentType.Note);

        var content = await _pages.GetContentAsync(page);
        await Assert.That(content.Revision).IsEqualTo(0);
        await Assert.That(content.Json).IsEqualTo(DocumentSchema.Write(DocumentSchema.Empty()));
    }

    [Test]
    public async Task Changing_the_type_changes_the_label_and_never_the_content()
    {
        var page = await _pages.CreateAsync("Boiler", type: DocumentType.Reference);
        var before = await _pages.GetContentAsync(page);

        await _pages.SetTypeAsync(page, DocumentType.Decision);

        await Assert.That((await _pages.FindAsync(page.Id))!.DocumentType).IsEqualTo(DocumentType.Decision);
        var after = await _pages.GetContentAsync(page);
        await Assert.That(after.Json).IsEqualTo(before.Json);
        await Assert.That(after.Revision).IsEqualTo(before.Revision);
    }

    [Test]
    public async Task The_width_is_saved_with_the_page()
    {
        var page = await _pages.CreateAsync("Timetable");

        await _pages.SetWidthAsync(page, PageWidth.Full);

        await Assert.That((await _pages.FindAsync(page.Id))!.Width).IsEqualTo(PageWidth.Full);
    }

    [Test]
    public async Task A_type_or_width_that_does_not_exist_is_refused()
    {
        var page = await _pages.CreateAsync("Notes");

        await Assert.That(() => _pages.CreateAsync("Odd", type: (DocumentType)99)).Throws<RuleException>();
        await Assert.That(() => _pages.SetTypeAsync(page, (DocumentType)99)).Throws<RuleException>();
        await Assert.That(() => _pages.SetWidthAsync(page, (PageWidth)99)).Throws<RuleException>();
        await Assert.That(page.DocumentType).IsEqualTo(DocumentType.Note);
        await Assert.That(page.Width).IsEqualTo(PageWidth.Readable);
    }

    [Test]
    public async Task A_conflicting_type_or_width_change_is_refused_and_goes_back()
    {
        var page = await _pages.CreateAsync("Notes");
        _store.ChangeElsewhere(page.Id);

        await Assert.That(() => _pages.SetTypeAsync(page, DocumentType.Journal)).Throws<RecordConflictException>();
        await Assert.That(() => _pages.SetWidthAsync(page, PageWidth.Wide)).Throws<RecordConflictException>();
        await Assert.That(page.DocumentType).IsEqualTo(DocumentType.Note);
        await Assert.That(page.Width).IsEqualTo(PageWidth.Readable);
    }
}
