using Avysen.Data.Database;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Tests.Database;

public class DatabaseMigratorTests
{
    private const string Schema = "SELECT name || ':' || sql FROM sqlite_master WHERE sql IS NOT NULL ORDER BY name";

    [Test]
    public async Task Creates_the_database_with_every_migration_in_a_new_data_directory()
    {
        using var database = new TemporaryDatabase();

        var copy = await database.CreateMigrator().MigrateAsync();

        await Assert.That(copy).IsNull();
        await Assert.That(File.Exists(database.Location.DatabasePath)).IsTrue();
        await Assert.That(Directory.Exists(database.BackupDirectory)).IsFalse();
        await using var context = database.CreateDbContext();
        await Assert.That(await context.Database.GetPendingMigrationsAsync()).IsEmpty();
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT name FROM sqlite_master WHERE type = 'table'"))
            .Contains("Settings");
    }

    [Test]
    public async Task Uses_write_ahead_logging()
    {
        using var database = new TemporaryDatabase();

        await database.CreateMigrator().MigrateAsync();

        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "PRAGMA journal_mode").Single())
            .IsEqualTo("wal");
    }

    [Test]
    public async Task Takes_no_copy_when_the_database_is_up_to_date()
    {
        using var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();

        var copy = await database.CreateMigrator().MigrateAsync();

        await Assert.That(copy).IsNull();
        await Assert.That(Directory.Exists(database.BackupDirectory)).IsFalse();
    }

    [Test]
    public async Task Copies_an_existing_database_before_migrating_it()
    {
        using var database = new TemporaryDatabase();
        Directory.CreateDirectory(database.DataDirectory);
        TemporaryDatabase.Execute(database.Location.DatabasePath, "CREATE TABLE Keep (Value TEXT); INSERT INTO Keep VALUES ('synthetic');");

        var copy = await database.CreateMigrator().MigrateAsync();

        await Assert.That(copy).IsNotNull();
        await Assert.That(Path.GetFileName(copy!)).IsEqualTo("avysen-before-migration-20261203T093000Z.db");
        await Assert.That(Path.GetDirectoryName(copy)).IsEqualTo(database.BackupDirectory);
        await Assert.That(TemporaryDatabase.Query(copy, "SELECT Value FROM Keep")).IsEquivalentTo(["synthetic"]);
        await Assert.That(TemporaryDatabase.Query(copy, "SELECT name FROM sqlite_master WHERE name = 'Settings'")).IsEmpty();
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Value FROM Keep")).IsEquivalentTo(["synthetic"]);
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT name FROM sqlite_master WHERE name = 'Settings'")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Restores_the_copy_when_a_migration_fails()
    {
        using var database = new TemporaryDatabase();
        Directory.CreateDirectory(database.DataDirectory);
        // A table the initial migration also creates makes that migration fail part-way.
        TemporaryDatabase.Execute(database.Location.DatabasePath,
            "CREATE TABLE Keep (Value TEXT); INSERT INTO Keep VALUES ('synthetic'); CREATE TABLE Settings (Other INTEGER);");
        var schemaBefore = TemporaryDatabase.Query(database.Location.DatabasePath, Schema);

        await Assert.That(() => database.CreateMigrator().MigrateAsync()).Throws<DatabaseMigrationException>();

        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, Schema)).IsEquivalentTo(schemaBefore);
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Value FROM Keep")).IsEquivalentTo(["synthetic"]);
        await Assert.That(Directory.GetFiles(database.BackupDirectory)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Migrations_match_the_model()
    {
        using var database = new TemporaryDatabase();
        await using var context = database.CreateDbContext();

        await Assert.That(context.Database.HasPendingModelChanges()).IsFalse();
    }
}
