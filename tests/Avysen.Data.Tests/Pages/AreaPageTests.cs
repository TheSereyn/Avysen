using Avysen.Core.Areas;
using Avysen.Core.Pages;
using Avysen.Core.Records;
using Avysen.Data.Areas;
using Avysen.Data.Pages;
using Microsoft.EntityFrameworkCore;
using TUnit.Assertions.Enums;

namespace Avysen.Data.Tests.Pages;

/// <summary>Areas holding pages (decision 0026), through the services and a real database.</summary>
public class AreaPageTests
{
    [Test]
    public async Task An_added_page_brings_every_page_inside_it_now_and_later()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");
        var boiler = await pages.CreateAsync("Boiler", house.Id);
        await pages.CreateAsync("Manual", boiler.Id);
        await pages.CreateAsync("Elsewhere");

        await pages.AddToAreaAsync(house, home.Id);
        var fuses = await pages.CreateAsync("Fuse box", boiler.Id);

        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id))).IsEquivalentTo(
            ["House (Added)", "  Boiler (Included)", "    Fuse box (Included)", "    Manual (Included)"], CollectionOrdering.Matching);
        await Assert.That((await pages.ListAreasAsync(fuses)).Select(pageArea => (pageArea.Area.Id, pageArea.State))).IsEquivalentTo([(home.Id, AreaPageState.Included)]);
        // Only the added page has a row: the pages inside it come through it.
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT COUNT(*) FROM AreaPages")).IsEquivalentTo(["1"]);
    }

    [Test]
    public async Task An_added_entry_is_a_record_with_a_uuid_v7_id_and_stamps()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");

        await pages.AddToAreaAsync(house, home.Id);

        var entry = (await new PageStore(database).ListAreaEntriesAsync(home.Id)).Single();
        await Assert.That((entry.AreaId, entry.PageId, entry.Kind)).IsEqualTo((home.Id, house.Id, AreaPageKind.Added));
        await Assert.That(entry.Id.Version).IsEqualTo(7);
        await Assert.That((entry.CreatedAt, entry.UpdatedAt, entry.Revision)).IsEqualTo((database.Time.GetUtcNow(), database.Time.GetUtcNow(), 1L));
        await Assert.That((entry.IsArchived, entry.DeletedAt)).IsEqualTo((false, (DateTimeOffset?)null));
    }

    [Test]
    public async Task A_page_can_be_in_several_areas_and_hidden_in_one_while_shown_in_another()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var work = await areas.CreateAsync("Work");
        var house = await pages.CreateAsync("House");
        var boiler = await pages.CreateAsync("Boiler", house.Id);
        var manual = await pages.CreateAsync("Manual", boiler.Id);
        await pages.AddToAreaAsync(house, home.Id);
        await pages.AddToAreaAsync(house, work.Id);

        await pages.HideInAreaAsync(boiler, work.Id);

        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id))).IsEquivalentTo(
            ["House (Added)", "  Boiler (Included)", "    Manual (Included)"], CollectionOrdering.Matching);
        await Assert.That(Describe(await pages.GetAreaTreeAsync(work.Id))).IsEquivalentTo(["House (Added)"]);
        await Assert.That(Describe(await pages.GetAreaTreeAsync(work.Id, includeHidden: true))).IsEquivalentTo(
            ["House (Added)", "  Boiler (Hidden)", "    Manual (InsideHidden)"], CollectionOrdering.Matching);
        await Assert.That((await pages.ListAreasAsync(house)).Select(pageArea => (pageArea.Area.Id, pageArea.State))).IsEquivalentTo(
            [(home.Id, AreaPageState.Added), (work.Id, AreaPageState.Added)], CollectionOrdering.Matching);
        await Assert.That((await pages.ListAreasAsync(manual)).Select(pageArea => (pageArea.Area.Id, pageArea.State))).IsEquivalentTo([(home.Id, AreaPageState.Included)]);

        // Hiding again changes nothing; showing brings it back with the page inside it.
        await pages.HideInAreaAsync(boiler, work.Id);
        await pages.ShowInAreaAsync(boiler, work.Id);
        await Assert.That(Describe(await pages.GetAreaTreeAsync(work.Id))).IsEquivalentTo(
            ["House (Added)", "  Boiler (Included)", "    Manual (Included)"], CollectionOrdering.Matching);
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT COUNT(*) FROM AreaPages")).IsEquivalentTo(["2"]);
    }

    [Test]
    public async Task A_page_added_inside_a_hidden_page_shows_at_the_top_of_the_area()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");
        var boiler = await pages.CreateAsync("Boiler", house.Id);
        var manual = await pages.CreateAsync("Manual", boiler.Id);
        await pages.CreateAsync("Warranty", manual.Id);
        await pages.AddToAreaAsync(house, home.Id);
        await pages.HideInAreaAsync(boiler, home.Id);

        await pages.AddToAreaAsync(manual, home.Id);

        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id))).IsEquivalentTo(
            ["House (Added)", "Manual (Added)", "  Warranty (Included)"], CollectionOrdering.Matching);
        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id, includeHidden: true))).IsEquivalentTo(
            ["House (Added)", "  Boiler (Hidden)", "    Manual (Added)", "      Warranty (Included)"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Adding_a_hidden_page_adds_it_and_adding_twice_changes_nothing()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");
        var boiler = await pages.CreateAsync("Boiler", house.Id);
        await pages.AddToAreaAsync(house, home.Id);
        await pages.HideInAreaAsync(boiler, home.Id);

        await pages.AddToAreaAsync(boiler, home.Id);
        await pages.AddToAreaAsync(boiler, home.Id);

        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id))).IsEquivalentTo(["House (Added)", "  Boiler (Added)"], CollectionOrdering.Matching);
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Kind || ',' || Revision FROM AreaPages ORDER BY Kind, Revision"))
            .IsEquivalentTo(["0,1", "0,2"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task An_area_holds_only_its_own_pages_not_its_sub_areas()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var garden = await areas.CreateAsync("Garden", home.Id);
        var plan = await pages.CreateAsync("Planting plan");

        await pages.AddToAreaAsync(plan, garden.Id);

        await Assert.That(await pages.GetAreaTreeAsync(home.Id)).IsEmpty();
        await Assert.That(Describe(await pages.GetAreaTreeAsync(garden.Id))).IsEquivalentTo(["Planting plan (Added)"]);
        await Assert.That((await pages.ListAreasAsync(plan)).Select(pageArea => (pageArea.Area.Id, pageArea.State))).IsEquivalentTo([(garden.Id, AreaPageState.Added)]);
    }

    [Test]
    public async Task A_page_moved_inside_an_added_page_joins_and_one_moved_out_leaves_unless_added_itself()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");
        var loose = await pages.CreateAsync("Loose notes");
        var boiler = await pages.CreateAsync("Boiler");
        await pages.CreateAsync("Manual", boiler.Id);
        await pages.AddToAreaAsync(house, home.Id);
        await pages.AddToAreaAsync(boiler, home.Id);
        var rows = TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Id || Revision FROM AreaPages ORDER BY Id");

        await pages.MoveAsync(loose, house.Id);
        await pages.MoveAsync(boiler, house.Id);
        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id))).IsEquivalentTo(
            ["House (Added)", "  Boiler (Added)", "    Manual (Included)", "  Loose notes (Included)"], CollectionOrdering.Matching);

        await pages.MoveAsync((await pages.FindAsync(loose.Id))!, null);
        await pages.MoveAsync((await pages.FindAsync(boiler.Id))!, null);
        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id))).IsEquivalentTo(
            ["Boiler (Added)", "  Manual (Included)", "House (Added)"], CollectionOrdering.Matching);
        await Assert.That(await pages.ListAreasAsync((await pages.FindAsync(loose.Id))!)).IsEmpty();

        // Moving wrote nothing to the Area's entries.
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Id || Revision FROM AreaPages ORDER BY Id"))
            .IsEquivalentTo(rows, CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_page_moved_inside_a_hidden_page_is_hidden_with_it()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");
        var boiler = await pages.CreateAsync("Boiler", house.Id);
        var loose = await pages.CreateAsync("Loose notes");
        await pages.AddToAreaAsync(house, home.Id);
        await pages.HideInAreaAsync(boiler, home.Id);

        await pages.MoveAsync(loose, boiler.Id);

        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id))).IsEquivalentTo(["House (Added)"]);
        await Assert.That(await pages.ListAreasAsync((await pages.FindAsync(loose.Id))!)).IsEmpty();
    }

    [Test]
    public async Task Removing_an_added_page_takes_it_out_with_those_inside_and_forgets_what_was_hidden_there()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");
        var boiler = await pages.CreateAsync("Boiler", house.Id);
        var manual = await pages.CreateAsync("Manual", boiler.Id);
        var shed = await pages.CreateAsync("Shed");
        var tools = await pages.CreateAsync("Tools", shed.Id);
        await pages.AddToAreaAsync(house, home.Id);
        await pages.AddToAreaAsync(shed, home.Id);
        await pages.HideInAreaAsync(manual, home.Id);
        await pages.HideInAreaAsync(tools, home.Id);

        await pages.RemoveFromAreaAsync(house, home.Id);

        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id, includeHidden: true))).IsEquivalentTo(
            ["Shed (Added)", "  Tools (Hidden)"], CollectionOrdering.Matching);
        await Assert.That(await pages.ListAreasAsync(boiler)).IsEmpty();
        // Adding it again brings every page inside it: the page hidden there before isn't hidden any more.
        await pages.AddToAreaAsync(house, home.Id);
        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id))).IsEquivalentTo(
            ["House (Added)", "  Boiler (Included)", "    Manual (Included)", "Shed (Added)"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Removing_a_page_added_inside_another_added_page_leaves_it_in_through_that_page()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");
        var boiler = await pages.CreateAsync("Boiler", house.Id);
        var manual = await pages.CreateAsync("Manual", boiler.Id);
        await pages.AddToAreaAsync(house, home.Id);
        await pages.AddToAreaAsync(boiler, home.Id);
        await pages.HideInAreaAsync(manual, home.Id);

        await pages.RemoveFromAreaAsync(boiler, home.Id);
        // Removing a page that was never added does nothing.
        await pages.RemoveFromAreaAsync(manual, home.Id);

        // House still brings Manual in, so it stays hidden.
        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id, includeHidden: true))).IsEquivalentTo(
            ["House (Added)", "  Boiler (Included)", "    Manual (Hidden)"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Hiding_needs_a_page_brought_in_by_a_page_above_it_and_both_live()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var old = await areas.CreateAsync("Old club");
        var house = await pages.CreateAsync("House");
        var boiler = await pages.CreateAsync("Boiler", house.Id);
        var shed = await pages.CreateAsync("Shed", house.Id);
        var elsewhere = await pages.CreateAsync("Elsewhere");
        await pages.AddToAreaAsync(house, home.Id);
        await pages.AddToAreaAsync(house, old.Id);
        await areas.ArchiveAsync(old);
        await pages.ArchiveAsync(shed);

        await Assert.That(() => pages.HideInAreaAsync(house, home.Id)).Throws<RuleException>()
            .WithMessage("This page was added to the area, so it can't be hidden there. Remove it from the area instead.");
        await Assert.That(() => pages.HideInAreaAsync(elsewhere, home.Id)).Throws<RuleException>().WithMessage("This page isn't in that area.");
        await Assert.That(() => pages.HideInAreaAsync(boiler, old.Id)).Throws<RuleException>().WithMessage("That area no longer exists.");
        await Assert.That(() => pages.HideInAreaAsync(shed, home.Id)).Throws<RuleException>().WithMessage("This page has been archived or deleted.");
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT COUNT(*) FROM AreaPages")).IsEquivalentTo(["2"]);
    }

    [Test]
    public async Task Adding_needs_a_live_page_and_a_live_area()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var removed = await areas.CreateAsync("Removed");
        await areas.DeleteAsync(removed);
        var house = await pages.CreateAsync("House");
        var gone = await pages.CreateAsync("Gone");
        await pages.DeleteAsync(gone);

        await Assert.That(() => pages.AddToAreaAsync(house, removed.Id)).Throws<RuleException>().WithMessage("That area no longer exists.");
        await Assert.That(() => pages.AddToAreaAsync(house, Guid.CreateVersion7())).Throws<RuleException>();
        await Assert.That(() => pages.AddToAreaAsync(gone, home.Id)).Throws<RuleException>().WithMessage("This page has been archived or deleted.");
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT COUNT(*) FROM AreaPages")).IsEquivalentTo(["0"]);
    }

    [Test]
    public async Task Archived_and_deleted_pages_leave_the_area_and_come_back_with_undo()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");
        var boiler = await pages.CreateAsync("Boiler", house.Id);
        var shed = await pages.CreateAsync("Shed");
        await pages.AddToAreaAsync(house, home.Id);
        await pages.AddToAreaAsync(shed, home.Id);
        await pages.HideInAreaAsync(boiler, home.Id);

        var deleted = await pages.DeleteAsync(house);
        var archived = await pages.ArchiveAsync(shed);

        await Assert.That(await pages.GetAreaTreeAsync(home.Id, includeHidden: true)).IsEmpty();
        // The entries stay while the pages are in the trash or the archive.
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT COUNT(*) FROM AreaPages")).IsEquivalentTo(["3"]);

        await pages.UndoAsync(deleted);
        await pages.UndoAsync(archived);
        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id, includeHidden: true))).IsEquivalentTo(
            ["House (Added)", "  Boiler (Hidden)", "Shed (Added)"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_live_page_inside_an_archived_added_page_stays_in_the_area_at_its_top()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");
        var boiler = await pages.CreateAsync("Boiler", house.Id);
        await pages.AddToAreaAsync(house, home.Id);
        // Archived on its own, as only a page archived before its parent and then restored can be.
        var archived = await pages.ArchiveAsync(boiler);
        await pages.ArchiveAsync((await pages.FindAsync(house.Id))!);
        await pages.UndoAsync(archived);

        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id))).IsEquivalentTo(["Boiler (Included)"]);
        await Assert.That((await pages.ListAreasAsync((await pages.FindAsync(boiler.Id))!)).Select(pageArea => (pageArea.Area.Id, pageArea.State))).IsEquivalentTo([(home.Id, AreaPageState.Included)]);
    }

    [Test]
    public async Task Archived_and_deleted_areas_are_left_out_of_a_page_s_areas_and_come_back_with_undo()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var home = await areas.CreateAsync("Home");
        var work = await areas.CreateAsync("Work");
        var allotment = await areas.CreateAsync("Allotment");
        var house = await pages.CreateAsync("House");
        foreach (var area in new[] { home, work, allotment })
        {
            await pages.AddToAreaAsync(house, area.Id);
        }

        var archived = await areas.ArchiveAsync(home);
        var deleted = await areas.DeleteAsync(work);

        await Assert.That((await pages.ListAreasAsync(house)).Select(pageArea => pageArea.Area.Name)).IsEquivalentTo(["Allotment"]);
        await Assert.That((await pages.FindContextAreasAsync(house)).Select(area => area.Name)).IsEquivalentTo(["Allotment"]);
        await areas.UndoAsync(archived);
        await areas.UndoAsync(deleted);
        await Assert.That((await pages.ListAreasAsync(house)).Select(pageArea => pageArea.Area.Name))
            .IsEquivalentTo(["Allotment", "Home", "Work"], CollectionOrdering.Matching);
        await Assert.That((await pages.FindContextAreasAsync(house)).Select(area => area.Name))
            .IsEquivalentTo(["Allotment", "Home", "Work"], CollectionOrdering.Matching);
        await Assert.That((await pages.FindContextAreasAsync(house, work.Id)).Select(area => area.Name)).IsEquivalentTo(["Work"]);
    }

    [Test]
    public async Task A_page_in_no_area_has_no_context_areas()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, _) = Services(database);
        var house = await pages.CreateAsync("House");

        await Assert.That(await pages.ListAreasAsync(house)).IsEmpty();
        await Assert.That(await pages.FindContextAreasAsync(house)).IsEmpty();
    }

    [Test]
    public async Task Saving_an_entry_changed_since_it_was_read_saves_nothing()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var store = new PageStore(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");
        var boiler = await pages.CreateAsync("Boiler", house.Id);
        await pages.AddToAreaAsync(house, home.Id);
        await pages.HideInAreaAsync(boiler, home.Id);
        var stale = (await store.ListAreaEntriesAsync(home.Id)).Single(entry => entry.PageId == boiler.Id);
        // Another window adds the hidden page, changing its entry.
        await pages.AddToAreaAsync(boiler, home.Id);
        var shed = await pages.CreateAsync("Shed");

        await Assert.That(() => store.SaveAreaEntriesAsync([new AreaPageEntry { AreaId = home.Id, PageId = shed.Id }], [], [stale]))
            .Throws<RecordConflictException>();

        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT COUNT(*) FROM AreaPages")).IsEquivalentTo(["2"]);
    }

    [Test]
    public async Task A_page_has_one_entry_in_an_area_and_entries_need_a_page_and_an_area()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var store = new PageStore(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");
        await pages.AddToAreaAsync(house, home.Id);

        await Assert.That(() => store.SaveAreaEntriesAsync([new AreaPageEntry { AreaId = home.Id, PageId = house.Id, Kind = AreaPageKind.Hidden }], [], []))
            .Throws<RecordConflictException>();
        await Assert.That(() => store.SaveAreaEntriesAsync([new AreaPageEntry { AreaId = Guid.CreateVersion7(), PageId = house.Id }], [], []))
            .Throws<DbUpdateException>();
        await Assert.That(() => store.SaveAreaEntriesAsync([new AreaPageEntry { AreaId = home.Id, PageId = Guid.CreateVersion7() }], [], []))
            .Throws<DbUpdateException>();
    }

    [Test]
    public async Task Two_adds_of_the_same_page_overlapping_leave_one_entry_and_the_second_is_a_conflict()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var store = new PageStore(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");
        // Both adds have read the Area as not holding the page, so both go on to insert it.
        var first = new AreaPageEntry { AreaId = home.Id, PageId = house.Id, Kind = AreaPageKind.Added };
        var second = new AreaPageEntry { AreaId = home.Id, PageId = house.Id, Kind = AreaPageKind.Added };

        await store.SaveAreaEntriesAsync([first], [], []);
        var conflict = await Assert.That(() => store.SaveAreaEntriesAsync([second], [], [])).Throws<RecordConflictException>();

        await Assert.That(conflict!.RecordId).IsEqualTo(first.Id);
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT COUNT(*) FROM AreaPages")).IsEquivalentTo(["1"]);
        // What the service does with that: the page is in the Area as wanted, so adding again is quiet.
        await pages.AddToAreaAsync(house, home.Id);
        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id))).IsEquivalentTo(["House (Added)"]);
    }

    [Test]
    public async Task Two_hides_of_the_same_page_overlapping_leave_one_entry_and_the_second_is_a_conflict()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, areas) = Services(database);
        var store = new PageStore(database);
        var home = await areas.CreateAsync("Home");
        var house = await pages.CreateAsync("House");
        var boiler = await pages.CreateAsync("Boiler", house.Id);
        await pages.AddToAreaAsync(house, home.Id);

        await store.SaveAreaEntriesAsync([new AreaPageEntry { AreaId = home.Id, PageId = boiler.Id, Kind = AreaPageKind.Hidden }], [], []);
        await Assert.That(() => store.SaveAreaEntriesAsync([new AreaPageEntry { AreaId = home.Id, PageId = boiler.Id, Kind = AreaPageKind.Hidden }], [], []))
            .Throws<RecordConflictException>();

        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT COUNT(*) FROM AreaPages WHERE Kind = 1")).IsEquivalentTo(["1"]);
        await pages.HideInAreaAsync(boiler, home.Id);
        await Assert.That(Describe(await pages.GetAreaTreeAsync(home.Id, includeHidden: true))).IsEquivalentTo(["House (Added)", "  Boiler (Hidden)"], CollectionOrdering.Matching);
    }

    /// <summary>Each node of a tree as its title and state, indented by depth.</summary>
    private static IEnumerable<string> Describe(IReadOnlyList<AreaPageNode> tree) =>
        PageService.Flatten(tree).Select(node => $"{new string(' ', node.Depth * 2)}{node.Page.Title} ({node.State})").ToList();

    private static (PageService Pages, AreaService Areas) Services(TemporaryDatabase database) =>
        (new PageService(new PageStore(database), new AreaStore(database), database.Time), new AreaService(new AreaStore(database), database.Time));

    private static async Task<TemporaryDatabase> MigratedDatabaseAsync()
    {
        var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        return database;
    }
}
