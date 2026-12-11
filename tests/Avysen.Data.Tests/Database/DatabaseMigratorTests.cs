using Avysen.Core.Backups;
using Avysen.Core.Settings;
using Avysen.Data.Backups;
using Avysen.Data.Database;
using Avysen.Data.Settings;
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
    public async Task Backs_up_an_existing_database_before_migrating_it()
    {
        using var database = new TemporaryDatabase();
        Directory.CreateDirectory(database.DataDirectory);
        TemporaryDatabase.Execute(database.Location.DatabasePath, "CREATE TABLE Keep (Value TEXT); INSERT INTO Keep VALUES ('synthetic');");

        var backup = await database.CreateMigrator().MigrateAsync();

        await Assert.That(backup).IsNotNull();
        await Assert.That(Path.GetFileName(backup!)).IsEqualTo("avysen-backup-20261203T093000Z-before-migration.zip");
        await Assert.That(Path.GetDirectoryName(backup)).IsEqualTo(database.BackupDirectory);

        var manifest = await BackupArchive.VerifyAsync(backup, CancellationToken.None);
        await Assert.That(manifest.Kind).IsEqualTo("before-migration");
        await Assert.That(manifest.SchemaVersion).IsNull();
        await Assert.That(manifest.Records).IsEquivalentTo(new Dictionary<string, long> { ["Keep"] = 1 });

        var unpacked = Path.Combine(database.DataDirectory, "unpacked");
        await BackupArchive.ExtractAsync(backup, unpacked, CancellationToken.None);
        var copy = Path.Combine(unpacked, BackupArchive.DatabaseEntry);
        await Assert.That(TemporaryDatabase.Query(copy, "SELECT Value FROM Keep")).IsEquivalentTo(["synthetic"]);
        await Assert.That(TemporaryDatabase.Query(copy, "SELECT name FROM sqlite_master WHERE name = 'Settings'")).IsEmpty();
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Value FROM Keep")).IsEquivalentTo(["synthetic"]);
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT name FROM sqlite_master WHERE name = 'Settings'")).Count().IsEqualTo(1);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task The_backup_before_migrating_includes_attachments_unless_the_user_left_them_out(bool include)
    {
        using var database = new TemporaryDatabase();
        Directory.CreateDirectory(database.DataDirectory);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "UpgradeFixtures", "avysen-0.2.5.db"), database.Location.DatabasePath);
        await new SettingsService(new SettingsStore(database)).SetAsync(BackupService.IncludeAttachmentsSetting, include);

        var backup = await database.CreateMigrator().MigrateAsync();

        await Assert.That((await BackupArchive.VerifyAsync(backup!, CancellationToken.None)).AttachmentsLeftOut).IsEqualTo(!include);
    }

    [Test]
    public async Task Leaves_the_database_alone_when_the_backup_fails()
    {
        using var database = new TemporaryDatabase();
        Directory.CreateDirectory(database.DataDirectory);
        TemporaryDatabase.Execute(database.Location.DatabasePath, "CREATE TABLE Keep (Value TEXT); INSERT INTO Keep VALUES ('synthetic');");
        // A file where the backup folder should be stops the backup.
        await File.WriteAllTextAsync(database.BackupDirectory, "");

        await Assert.That(() => database.CreateMigrator().MigrateAsync()).Throws<DatabaseMigrationException>();

        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT name FROM sqlite_master WHERE name = 'Settings'")).IsEmpty();
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Value FROM Keep")).IsEquivalentTo(["synthetic"]);
    }

    [Test]
    public async Task Restores_the_backup_when_a_migration_fails()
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
