using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Avysen.Data.Tests.Database;

public class AreaColourMigrationTests
{
    [Test]
    public async Task Existing_areas_get_the_colours_in_turn_oldest_first_and_those_in_use_before_the_rest()
    {
        using var database = new TemporaryDatabase();
        Directory.CreateDirectory(database.DataDirectory);
        await using (var context = database.CreateDbContext())
        {
            await context.GetService<IMigrator>().MigrateAsync("AddCaptures");
        }

        // Added newest first, so that the order they are stored in isn't the order they were created in.
        var areas = Enumerable.Range(1, 11).Reverse().Select(i =>
            $"('0193A1B2-0000-7000-8000-{i:000000000000}', 'Area {i}', {i}, {i}, 1, {(i == 2 ? 1 : 0)}, {(i == 3 ? "5" : "NULL")})");
        TemporaryDatabase.Execute(database.Location.DatabasePath,
            $"INSERT INTO Areas (Id, Name, CreatedAt, UpdatedAt, Revision, IsArchived, DeletedAt) VALUES {string.Join(", ", areas)};");

        await database.CreateMigrator().MigrateAsync();

        // Area 2 is archived and area 3 deleted, so they come last. The ninth colour is the first again.
        var rows = TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Name || ':' || Colour FROM Areas ORDER BY CreatedAt");
        await Assert.That(rows).IsEquivalentTo(
            ["Area 1:0", "Area 2:1", "Area 3:2", "Area 4:1", "Area 5:2", "Area 6:3", "Area 7:4", "Area 8:5", "Area 9:6", "Area 10:7", "Area 11:0"],
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }
}
