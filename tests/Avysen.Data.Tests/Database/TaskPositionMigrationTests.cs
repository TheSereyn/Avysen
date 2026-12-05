using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Avysen.Data.Tests.Database;

public class TaskPositionMigrationTests
{
    [Test]
    public async Task Existing_tasks_get_their_creation_time_as_their_position()
    {
        using var database = new TemporaryDatabase();
        Directory.CreateDirectory(database.DataDirectory);
        await using (var context = database.CreateDbContext())
        {
            await context.GetService<IMigrator>().MigrateAsync("AddSubtasks");
        }

        TemporaryDatabase.Execute(database.Location.DatabasePath, """
            INSERT INTO Tasks (Id, Title, Notes, Status, Priority, CreatedAt, UpdatedAt, Revision, IsArchived)
            VALUES ('0193A1B2-0000-7000-8000-000000000001', 'First', '', 0, 0, 638870000000000000, 638870000000000000, 1, 0),
                   ('0193A1B2-0000-7000-8000-000000000002', 'Second', '', 0, 0, 638870000100000000, 638870000100000000, 1, 0);
            """);

        await database.CreateMigrator().MigrateAsync();

        var rows = TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Title || ':' || (Position = CreatedAt) FROM Tasks ORDER BY Position");
        await Assert.That(rows).IsEquivalentTo(["First:1", "Second:1"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }
}
