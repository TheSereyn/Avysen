using Avysen.Core.Areas;
using Avysen.Core.Records;
using Avysen.Data.Areas;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Tests.Areas;

public class AreaStoreTests
{
    [Test]
    public async Task Lists_only_areas_that_are_neither_archived_nor_deleted()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new AreaStore(database);
        var home = new Area { Name = "Home" };
        var archived = new Area { Name = "Old job" };
        var deleted = new Area { Name = "Mistake" };
        foreach (var area in new[] { home, archived, deleted })
        {
            await store.AddAsync(area);
        }

        archived.IsArchived = true;
        deleted.DeletedAt = database.Time.GetUtcNow();
        await store.UpdateAsync([archived, deleted]);

        var listed = await store.ListAsync();
        await Assert.That(listed.Select(area => area.Name)).IsEquivalentTo(["Home"]);
    }

    [Test]
    public async Task Finds_an_area_whether_or_not_it_is_archived_or_deleted()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new AreaStore(database);
        var archived = new Area { Name = "Old job" };
        var deleted = new Area { Name = "Mistake" };
        await store.AddAsync(archived);
        await store.AddAsync(deleted);
        archived.IsArchived = true;
        deleted.DeletedAt = database.Time.GetUtcNow();
        await store.UpdateAsync([archived, deleted]);

        await Assert.That((await store.FindAsync(archived.Id))!.IsArchived).IsTrue();
        await Assert.That((await store.FindAsync(deleted.Id))!.DeletedAt).IsNotNull();
        await Assert.That(await store.FindAsync(Guid.CreateVersion7())).IsNull();
    }

    [Test]
    public async Task Stores_the_parent()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new AreaStore(database);
        var home = new Area { Name = "Home" };
        await store.AddAsync(home);
        await store.AddAsync(new Area { Name = "Garden", ParentId = home.Id });

        var garden = (await store.ListAsync()).Single(area => area.Name == "Garden");

        await Assert.That(garden.ParentId).IsEqualTo(home.Id);
    }

    [Test]
    public async Task Stores_the_colour()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new AreaStore(database);
        await store.AddAsync(new Area { Name = "Home", Colour = AreaColour.Teal });

        await Assert.That((await store.ListAsync()).Single().Colour).IsEqualTo(AreaColour.Teal);
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT CAST(Colour AS TEXT) FROM Areas")).IsEquivalentTo(["3"]);
    }

    [Test]
    public async Task A_parent_must_exist()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new AreaStore(database);

        await Assert.That(() => store.AddAsync(new Area { Name = "Orphan", ParentId = Guid.CreateVersion7() })).Throws<DbUpdateException>();
    }

    [Test]
    public async Task An_update_of_several_areas_saves_all_or_none()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new AreaStore(database);
        var home = new Area { Name = "Home" };
        var garden = new Area { Name = "Garden" };
        await store.AddAsync(home);
        await store.AddAsync(garden);
        var staleGarden = (await store.ListAsync()).Single(area => area.Name == "Garden");
        garden.Name = "Yard";
        await store.UpdateAsync([garden]);

        home.IsArchived = true;
        staleGarden.IsArchived = true;

        await Assert.That(() => store.UpdateAsync([home, staleGarden])).Throws<RecordConflictException>();
        await Assert.That((await store.ListAsync()).Select(area => area.Name)).IsEquivalentTo(["Home", "Yard"]);
    }

    private static async Task<TemporaryDatabase> MigratedDatabaseAsync()
    {
        var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        return database;
    }
}
