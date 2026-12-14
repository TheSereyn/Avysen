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
        _store.Time = _time;
        _pages = new PageService(_store, _areaStore, _time);
        _areas = new AreaService(_areaStore, _time);
    }

    [Test]
    public async Task Recent_pages_are_the_latest_edited_first_counting_content_saves_and_leaving_out_the_trash()
    {
        var oldest = await _pages.CreateAsync("Alarm codes");
        var renamed = await _pages.CreateAsync("Garden");
        var typedIn = await _pages.CreateAsync("Weekly review");
        var trashed = await _pages.CreateAsync("Old notes");
        var other = await _pages.CreateAsync("Boiler");
        var start = _time.GetUtcNow();
        _store.SetUpdatedAt(oldest.Id, start);
        _store.SetUpdatedAt(renamed.Id, start.AddHours(2));
        _store.SetUpdatedAt(typedIn.Id, start.AddHours(1));
        _store.SetContentEditedAt(typedIn.Id, start.AddHours(3));
        _store.SetUpdatedAt(trashed.Id, start.AddHours(9));
        _store.SetUpdatedAt(other.Id, start.AddHours(2));
        await _pages.DeleteAsync((await _store.FindAsync(trashed.Id))!);

        var recent = await _pages.GetRecentAsync(10);

        // Garden and Boiler were edited at the same moment, so they are in title order.
        await Assert.That(recent.Select(page => page.Title)).IsEquivalentTo(["Weekly review", "Boiler", "Garden", "Alarm codes"], CollectionOrdering.Matching);
        await Assert.That((await _pages.GetRecentAsync(2)).Select(page => page.Title)).IsEquivalentTo(["Weekly review", "Boiler"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Creating_a_page_trims_its_title_and_starts_as_a_readable_note()
    {
        var page = await _pages.CreateAsync("  Meeting notes  ");

        await Assert.That(page.Title).IsEqualTo("Meeting notes");
        await Assert.That(page.ParentId).IsNull();
        await Assert.That(page.Width).IsEqualTo(PageWidth.Readable);
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task A_page_can_have_no_title_and_is_shown_as_untitled(string title)
    {
        var page = await _pages.CreateAsync(title);

        await Assert.That(page.Title).IsEqualTo("");
        await Assert.That(page.DisplayTitle).IsEqualTo("Untitled");
    }

    [Test]
    public async Task Renaming_a_page_to_nothing_makes_it_untitled_again()
    {
        var page = await _pages.CreateAsync("Garden");

        await _pages.RenameAsync(page, "  ");

        await Assert.That((await _pages.FindAsync(page.Id))!.Title).IsEqualTo("");
    }

    [Test]
    public async Task Untitled_pages_sort_among_the_titles_as_Untitled()
    {
        await _pages.CreateAsync("Zebra");
        await _pages.CreateAsync("");
        await _pages.CreateAsync("Garden");

        await Assert.That((await _pages.GetTreeAsync()).Select(node => node.Page.DisplayTitle)).IsEquivalentTo(["Garden", "Untitled", "Zebra"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task An_untitled_page_is_offered_to_links_as_Untitled()
    {
        var page = await _pages.CreateAsync("");

        await Assert.That((await _pages.FindLinkTargetsAsync("untitled")).Select(target => (target.Id, target.Title))).IsEquivalentTo([(page.Id, "Untitled")]);
        await Assert.That((await _pages.DescribeLinkTargetsAsync([(RecordKind.Page, page.Id)])).Single().Title).IsEqualTo("Untitled");
    }

    [Test]
    public async Task A_title_longer_than_the_limit_is_refused()
    {
        await Assert.That(() => _pages.CreateAsync(new string('a', LibraryPage.TitleMaxLength + 1))).Throws<RuleException>();
    }

    [Test]
    public async Task A_page_made_inside_another_is_in_the_same_areas()
    {
        var home = await _areas.CreateAsync("Home");
        var garden = await _pages.CreateAsync("Garden");
        await _pages.AddToAreaAsync(garden, home.Id);

        var plan = await _pages.CreateAsync("Planting plan", garden.Id);

        await Assert.That(plan.ParentId).IsEqualTo(garden.Id);
        await Assert.That((await _pages.ListAreasAsync(plan)).Select(pageArea => (pageArea.Area.Id, pageArea.State))).IsEquivalentTo([(home.Id, AreaPageState.Included)]);
    }

    [Test]
    public async Task Adding_a_page_that_another_add_just_added_changes_nothing_and_is_not_an_error()
    {
        var home = await _areas.CreateAsync("Home");
        var garden = await _pages.CreateAsync("Garden");
        _store.BeforeSavingAreaEntries = () => _store.SaveAreaEntriesAsync([new AreaPageEntry { AreaId = home.Id, PageId = garden.Id, Kind = AreaPageKind.Added }], [], []);

        await _pages.AddToAreaAsync(garden, home.Id);

        await Assert.That(_store.AreaEntries.Select(entry => (entry.PageId, entry.Kind))).IsEquivalentTo([(garden.Id, AreaPageKind.Added)]);
    }

    [Test]
    public async Task Adding_a_hidden_page_that_another_add_just_added_changes_nothing_and_is_not_an_error()
    {
        var home = await _areas.CreateAsync("Home");
        var house = await _pages.CreateAsync("House");
        var boiler = await _pages.CreateAsync("Boiler", house.Id);
        await _pages.AddToAreaAsync(house, home.Id);
        await _pages.HideInAreaAsync(boiler, home.Id);
        _store.BeforeSavingAreaEntries = async () =>
        {
            var hidden = (await _store.ListAreaEntriesAsync(home.Id)).Single(entry => entry.PageId == boiler.Id);
            hidden.Kind = AreaPageKind.Added;
            await _store.SaveAreaEntriesAsync([], [hidden], []);
        };

        await _pages.AddToAreaAsync(boiler, home.Id);

        await Assert.That(_store.AreaEntries.Single(entry => entry.PageId == boiler.Id).Kind).IsEqualTo(AreaPageKind.Added);
    }

    [Test]
    public async Task Adding_a_hidden_page_that_another_save_removed_is_still_a_conflict()
    {
        var home = await _areas.CreateAsync("Home");
        var house = await _pages.CreateAsync("House");
        var boiler = await _pages.CreateAsync("Boiler", house.Id);
        await _pages.AddToAreaAsync(house, home.Id);
        await _pages.HideInAreaAsync(boiler, home.Id);
        _store.BeforeSavingAreaEntries = async () =>
        {
            var hidden = (await _store.ListAreaEntriesAsync(home.Id)).Single(entry => entry.PageId == boiler.Id);
            await _store.SaveAreaEntriesAsync([], [], [hidden]);
        };

        await Assert.That(() => _pages.AddToAreaAsync(boiler, home.Id)).Throws<RecordConflictException>();
    }

    [Test]
    public async Task Hiding_a_page_that_another_hide_just_hid_changes_nothing_and_is_not_an_error()
    {
        var home = await _areas.CreateAsync("Home");
        var house = await _pages.CreateAsync("House");
        var boiler = await _pages.CreateAsync("Boiler", house.Id);
        await _pages.AddToAreaAsync(house, home.Id);
        _store.BeforeSavingAreaEntries = () => _store.SaveAreaEntriesAsync([new AreaPageEntry { AreaId = home.Id, PageId = boiler.Id, Kind = AreaPageKind.Hidden }], [], []);

        await _pages.HideInAreaAsync(boiler, home.Id);

        await Assert.That(_store.AreaEntries.Where(entry => entry.PageId == boiler.Id).Select(entry => entry.Kind)).IsEquivalentTo([AreaPageKind.Hidden]);
    }

    [Test]
    public async Task Hiding_a_page_that_another_save_added_in_the_meantime_is_still_a_conflict()
    {
        var home = await _areas.CreateAsync("Home");
        var house = await _pages.CreateAsync("House");
        var boiler = await _pages.CreateAsync("Boiler", house.Id);
        await _pages.AddToAreaAsync(house, home.Id);
        _store.BeforeSavingAreaEntries = () => _store.SaveAreaEntriesAsync([new AreaPageEntry { AreaId = home.Id, PageId = boiler.Id, Kind = AreaPageKind.Added }], [], []);

        await Assert.That(() => _pages.HideInAreaAsync(boiler, home.Id)).Throws<RecordConflictException>();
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
    [Arguments(false)]
    [Arguments(true)]
    public async Task Pages_with_the_same_title_are_in_the_order_they_were_created(bool newestFirst)
    {
        _store.ListNewestFirst = newestFirst;
        var parent = await _pages.CreateAsync("Garden");
        var topFirst = await CreateLaterAsync("Untitled");
        var topSecond = await CreateLaterAsync("Untitled");
        var insideFirst = await CreateLaterAsync("Untitled", parent.Id);
        var insideSecond = await CreateLaterAsync("Untitled", parent.Id);

        var tree = await _pages.GetTreeAsync();

        await Assert.That(tree.Select(node => node.Page.Id)).IsEquivalentTo([parent.Id, topFirst.Id, topSecond.Id], CollectionOrdering.Matching);
        await Assert.That(tree[0].Children.Select(node => node.Page.Id)).IsEquivalentTo([insideFirst.Id, insideSecond.Id], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task An_Areas_pages_with_the_same_title_are_in_the_order_they_were_created(bool newestFirst)
    {
        _store.ListNewestFirst = newestFirst;
        var home = await _areas.CreateAsync("Home");
        var house = await _pages.CreateAsync("House");
        var first = await CreateLaterAsync("Untitled", house.Id);
        var second = await CreateLaterAsync("Untitled", house.Id);
        await _pages.AddToAreaAsync(house, home.Id);

        var tree = await _pages.GetAreaTreeAsync(home.Id);

        await Assert.That(tree.Single().Children.Select(node => node.Page.Id)).IsEquivalentTo([first.Id, second.Id], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Pages_with_the_same_title_and_created_time_are_in_the_same_order_whatever_order_the_store_lists_them_in()
    {
        for (var i = 0; i < 5; i++)
        {
            await _pages.CreateAsync("Untitled");
        }

        var listedOldestFirst = (await _pages.GetTreeAsync()).Select(node => node.Page.Id).ToList();
        _store.ListNewestFirst = true;
        var listedNewestFirst = (await _pages.GetTreeAsync()).Select(node => node.Page.Id).ToList();

        await Assert.That(listedNewestFirst).IsEquivalentTo(listedOldestFirst, CollectionOrdering.Matching);
    }

    private async Task<LibraryPage> CreateLaterAsync(string title, Guid? parentId = null)
    {
        _time.Advance(TimeSpan.FromSeconds(1));
        return await _pages.CreateAsync(title, parentId);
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
    public async Task Archiving_or_deleting_an_area_leaves_its_pages_as_they_are()
    {
        var home = await _areas.CreateAsync("Home");
        var work = await _areas.CreateAsync("Work");
        var page = await _pages.CreateAsync("Boiler manual");
        await _pages.AddToAreaAsync(page, home.Id);
        var other = await _pages.CreateAsync("Handbook");
        await _pages.AddToAreaAsync(other, work.Id);
        var before = (await _pages.FindAsync(page.Id))!.Revision;

        var archived = await _areas.ArchiveAsync(home);
        await _areas.DeleteAsync(work);

        await Assert.That((await _pages.FindAsync(page.Id))!.Revision).IsEqualTo(before);
        await Assert.That((await _pages.GetTreeAsync()).Count).IsEqualTo(2);
        await Assert.That(await _pages.ListAreasAsync(page)).IsEmpty();

        await _areas.UndoAsync(archived);
        await Assert.That((await _pages.ListAreasAsync(page)).Select(pageArea => pageArea.Area.Name)).IsEquivalentTo(["Home"]);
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

    public static IEnumerable<DocumentType> Templates() => DocumentTemplates.All.Select(template => template.Type);

    [Test]
    [MethodDataSource(nameof(Templates))]
    public async Task An_empty_page_can_start_from_each_template_which_fills_it_and_is_recorded(DocumentType template)
    {
        var page = await _pages.CreateAsync("Boiler");

        await _pages.StartFromTemplateAsync(page, template);

        var stored = (await _pages.FindAsync(page.Id))!;
        await Assert.That(stored.DocumentType).IsEqualTo(template);
        var content = await _pages.GetContentAsync(stored);
        await Assert.That(content.Json).IsEqualTo(DocumentSchema.Write(DocumentTemplates.For(template) ?? DocumentSchema.Empty()));
        await Assert.That(DocumentSchema.IsEmpty(PageService.ReadContent(content))).IsEqualTo(template == DocumentType.Note);
    }

    [Test]
    public async Task A_page_with_content_cannot_start_from_a_template_and_keeps_its_type_and_content()
    {
        var page = await _pages.CreateAsync("Boiler", type: DocumentType.Reference);
        var before = await _pages.GetContentAsync(page);

        await Assert.That(() => _pages.StartFromTemplateAsync(page, DocumentType.Decision)).Throws<RuleException>();

        await Assert.That((await _pages.FindAsync(page.Id))!.DocumentType).IsEqualTo(DocumentType.Reference);
        await Assert.That((await _pages.GetContentAsync(page)).Json).IsEqualTo(before.Json);
        await Assert.That(page.DocumentType).IsEqualTo(DocumentType.Reference);
    }

    [Test]
    public async Task A_page_whose_content_was_typed_and_deleted_is_still_empty_and_can_start_from_a_template()
    {
        var page = await _pages.CreateAsync("Boiler");
        var content = await _pages.GetContentAsync(page);
        await _pages.SaveContentAsync(content, DocumentSchema.Write(DocumentSchema.Empty()).Select(character => (byte)character).ToArray());

        await _pages.StartFromTemplateAsync(page, DocumentType.Journal);

        await Assert.That((await _pages.GetContentAsync(page)).Json).IsEqualTo(DocumentSchema.Write(DocumentTemplates.For(DocumentType.Journal)!));
    }

    [Test]
    public async Task A_template_that_does_not_exist_is_refused()
    {
        var page = await _pages.CreateAsync("Boiler");

        await Assert.That(() => _pages.StartFromTemplateAsync(page, (DocumentType)99)).Throws<RuleException>();
        await Assert.That(page.DocumentType).IsEqualTo(DocumentType.Note);
    }

    [Test]
    public async Task Starting_from_a_template_after_a_change_elsewhere_is_refused_and_goes_back()
    {
        var page = await _pages.CreateAsync("Boiler");
        _store.ChangeElsewhere(page.Id);

        await Assert.That(() => _pages.StartFromTemplateAsync(page, DocumentType.Meeting)).Throws<RecordConflictException>();

        await Assert.That(page.DocumentType).IsEqualTo(DocumentType.Note);
        await Assert.That((await _store.FindContentAsync(page.Id))).IsNull();
    }

    [Test]
    public async Task The_width_is_saved_with_the_page()
    {
        var page = await _pages.CreateAsync("Timetable");

        await _pages.SetWidthAsync(page, PageWidth.Full);

        await Assert.That((await _pages.FindAsync(page.Id))!.Width).IsEqualTo(PageWidth.Full);
    }

    [Test]
    public async Task A_template_or_width_that_does_not_exist_is_refused()
    {
        var page = await _pages.CreateAsync("Notes");

        await Assert.That(() => _pages.CreateAsync("Odd", type: (DocumentType)99)).Throws<RuleException>();
        await Assert.That(() => _pages.SetWidthAsync(page, (PageWidth)99)).Throws<RuleException>();
        await Assert.That(page.Width).IsEqualTo(PageWidth.Readable);
    }

    [Test]
    public async Task A_conflicting_width_change_is_refused_and_goes_back()
    {
        var page = await _pages.CreateAsync("Notes");
        _store.ChangeElsewhere(page.Id);

        await Assert.That(() => _pages.SetWidthAsync(page, PageWidth.Wide)).Throws<RecordConflictException>();
        await Assert.That(page.Width).IsEqualTo(PageWidth.Readable);
    }
}
