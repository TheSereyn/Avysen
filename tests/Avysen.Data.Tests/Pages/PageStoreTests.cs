using Avysen.Core.Areas;
using Avysen.Core.Pages;
using Avysen.Core.Records;
using Avysen.Data.Areas;
using Avysen.Data.Pages;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Tests.Pages;

public class PageStoreTests
{
    [Test]
    public async Task Lists_only_pages_that_are_neither_archived_nor_deleted()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new PageStore(database);
        var notes = new LibraryPage { Title = "Notes" };
        var archived = new LibraryPage { Title = "Old plans" };
        var deleted = new LibraryPage { Title = "Mistake" };
        foreach (var page in new[] { notes, archived, deleted })
        {
            await store.AddAsync(page);
        }

        archived.IsArchived = true;
        deleted.DeletedAt = database.Time.GetUtcNow();
        await store.UpdateAsync([archived, deleted]);

        await Assert.That((await store.ListAsync()).Select(page => page.Title)).IsEquivalentTo(["Notes"]);
        await Assert.That((await store.FindAsync(archived.Id))!.IsArchived).IsTrue();
        await Assert.That((await store.FindAsync(deleted.Id))!.DeletedAt).IsNotNull();
        await Assert.That(await store.FindAsync(Guid.CreateVersion7())).IsNull();
    }

    [Test]
    public async Task Stores_every_field_and_the_record_stamps()
    {
        using var database = await MigratedDatabaseAsync();
        var area = new Area { Name = "Home" };
        await new AreaStore(database).AddAsync(area);
        var store = new PageStore(database);
        var parent = new LibraryPage { Title = "Garden" };
        await store.AddAsync(parent);
        var page = new LibraryPage
        {
            Title = "Planting plan",
            ParentId = parent.Id,
            AreaId = area.Id,
            DocumentType = DocumentType.Reference,
            Width = PageWidth.Wide,
        };
        await store.AddAsync(page);

        var stored = (await store.FindAsync(page.Id))!;

        await Assert.That(stored.Title).IsEqualTo("Planting plan");
        await Assert.That(stored.ParentId).IsEqualTo(parent.Id);
        await Assert.That(stored.AreaId).IsEqualTo(area.Id);
        await Assert.That(stored.DocumentType).IsEqualTo(DocumentType.Reference);
        await Assert.That(stored.Width).IsEqualTo(PageWidth.Wide);
        await Assert.That(stored.Id.Version).IsEqualTo(7);
        await Assert.That(stored.Revision).IsEqualTo(1);
        await Assert.That(stored.CreatedAt).IsEqualTo(database.Time.GetUtcNow());
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT CAST(DocumentType AS TEXT) || ',' || CAST(Width AS TEXT) FROM Pages WHERE ParentId IS NOT NULL"))
            .IsEquivalentTo(["1,1"]);
    }

    [Test]
    public async Task A_parent_and_an_area_must_exist()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new PageStore(database);

        await Assert.That(() => store.AddAsync(new LibraryPage { Title = "Orphan", ParentId = Guid.CreateVersion7() })).Throws<DbUpdateException>();
        await Assert.That(() => store.AddAsync(new LibraryPage { Title = "Nowhere", AreaId = Guid.CreateVersion7() })).Throws<DbUpdateException>();
    }

    [Test]
    public async Task Deleting_a_page_with_those_beneath_it_saves_all_or_none()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new PageStore(database);
        var service = new PageService(store, new AreaStore(database), database.Time);
        var garden = await service.CreateAsync("Garden");
        var plan = await service.CreateAsync("Planting plan", garden.Id);
        await service.CreateAsync("Seeds", plan.Id);
        // Another window renames a page beneath, so the delete meets a newer version of it.
        var stalePlan = (await store.FindAsync(plan.Id))!;
        stalePlan.Title = "Plan";
        await store.UpdateAsync([stalePlan]);

        await Assert.That(() => service.DeleteAsync(garden)).ThrowsNothing();

        // The delete read the page beneath afresh, so it took the newer version, and all three went.
        await Assert.That(await store.ListAsync()).IsEmpty();
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT COUNT(*) FROM Pages WHERE DeletedAt IS NOT NULL")).IsEquivalentTo(["3"]);
    }

    [Test]
    public async Task A_delete_that_meets_a_newer_version_of_the_page_saves_nothing()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new PageStore(database);
        var service = new PageService(store, new AreaStore(database), database.Time);
        var garden = await service.CreateAsync("Garden");
        await service.CreateAsync("Planting plan", garden.Id);
        var elsewhere = (await store.FindAsync(garden.Id))!;
        elsewhere.Title = "Yard";
        await store.UpdateAsync([elsewhere]);

        await Assert.That(() => service.DeleteAsync(garden)).Throws<RecordConflictException>();

        await Assert.That((await store.ListAsync()).Select(page => page.Title)).IsEquivalentTo(["Yard", "Planting plan"], TUnit.Assertions.Enums.CollectionOrdering.Any);
    }

    private static async Task<TemporaryDatabase> MigratedDatabaseAsync()
    {
        var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        return database;
    }
}
