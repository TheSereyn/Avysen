using System.Globalization;
using System.Security.Cryptography;
using Avysen.Core.Areas;
using Avysen.Core.Backups;
using Avysen.Core.Captures;
using Avysen.Core.Pages;
using Avysen.Core.Tasks;
using Avysen.Data.Areas;
using Avysen.Data.Backups;
using Avysen.Data.Captures;
using Avysen.Data.Pages;
using Avysen.Data.Settings;
using Avysen.Data.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Avysen.Data.Tests.Backups;

public class RestoreStoreTests
{
    // Shared like the host's, so the expected schemas are built once for the whole class.
    private static readonly ExpectedSchema _expectedSchema = new(TimeProvider.System);

    [Test]
    public async Task Restores_a_backup_into_a_clean_data_directory_with_every_record_and_file()
    {
        using var source = await BackupStoreTests.MigratedAsync();
        await FillAsync(source);
        var backup = (await source.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        var manifest = await BackupArchive.VerifyAsync(backup.Path, CancellationToken.None);
        // A clean install: the app has started once and made an empty database.
        using var clean = await BackupStoreTests.MigratedAsync();

        var details = await RestoreStore(clean).CheckAsync(backup.Path);
        await RestoreStore(clean).StageAsync(backup.Path);
        var applied = PendingRestore(clean).Apply();

        await Assert.That(applied).IsTrue();
        await Assert.That(details).IsEqualTo(new BackupDetails(backup.CreatedAt, BackupKind.Manual, TemporaryDatabase.AppVersion, manifest.Records.Values.Sum()));
        await Assert.That(details.Records).IsGreaterThanOrEqualTo(8);
        // The file swapped in is byte for byte the one the manifest describes.
        var described = manifest.Files.Single(file => file.Path == BackupArchive.DatabaseEntry);
        await Assert.That(Convert.ToHexStringLower(await HashAsync(clean.Location.DatabasePath))).IsEqualTo(described.Sha256);
        await Assert.That(new FileInfo(clean.Location.DatabasePath).Length).IsEqualTo(described.Size);
        await Assert.That(Directory.Exists(Path.Combine(clean.DataDirectory, Data.Backups.PendingRestore.FolderName))).IsFalse();

        // Every row of every table matches, read after the restored database has been migrated and opened as the app would.
        await Assert.That(await clean.CreateMigrator().MigrateAsync()).IsNull();
        await Assert.That(Dump(clean.Location.DatabasePath)).IsEquivalentTo(Dump(source.Location.DatabasePath));
        await using var context = clean.CreateDbContext();
        await Assert.That(await context.Tasks.Select(task => task.Title).OrderBy(title => title).ToListAsync())
            .IsEquivalentTo(["Book the MOT", "Mow the lawn", "Trim the edges"]);
        await Assert.That(await context.AreaPages.CountAsync()).IsEqualTo(2);
        var pages = new PageService(new PageStore(clean), new AreaStore(clean), clean.Time);
        var home = (await new AreaStore(clean).ListAsync()).Single(area => area.Name == "Home");
        await Assert.That(PageService.Flatten(await pages.GetAreaTreeAsync(home.Id, includeHidden: true)).Select(node => $"{node.Page.Title} ({node.State})"))
            .IsEquivalentTo(["House (Added)", "Boiler (Hidden)"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Restores_a_backup_made_by_0_3_which_is_then_upgraded_with_its_pages_in_their_areas()
    {
        using var old = new TemporaryDatabase();
        Directory.CreateDirectory(old.DataDirectory);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "UpgradeFixtures", "avysen-0.3.0.db"), old.Location.DatabasePath);
        var backup = (await old.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        using var current = await BackupStoreTests.MigratedAsync();

        await RestoreStore(current).StageAsync(backup.Path);
        await Assert.That(PendingRestore(current).Apply()).IsTrue();
        await current.CreateMigrator().MigrateAsync();

        var pages = new PageService(new PageStore(current), new AreaStore(current), current.Time);
        var plan = PageService.Flatten(await pages.GetTreeAsync()).Single(node => node.Page.Title == "Planting plan");
        await Assert.That((await pages.ListAreasAsync(plan.Page)).Select(pageArea => (pageArea.Area.Name, pageArea.State)))
            .IsEquivalentTo([("Allotment", AreaPageState.Added)]);
    }

    [Test]
    public async Task Restores_a_backup_made_by_0_2_which_is_then_upgraded()
    {
        using var old = new TemporaryDatabase();
        Directory.CreateDirectory(old.DataDirectory);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "UpgradeFixtures", "avysen-0.2.0.db"), old.Location.DatabasePath);
        var backup = (await old.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        using var current = await BackupStoreTests.MigratedAsync();

        await RestoreStore(current).StageAsync(backup.Path);
        await Assert.That(PendingRestore(current).Apply()).IsTrue();
        await current.CreateMigrator().MigrateAsync();

        // In 0.2 areas had no colour; those in use now have different ones.
        var colours = (await new AreaStore(current).ListAsync()).Select(area => area.Colour).ToList();
        await Assert.That(colours).IsNotEmpty();
        await Assert.That(colours.Distinct().Count()).IsEqualTo(colours.Count);
    }

    [Test]
    [MethodDataSource(nameof(ReleasedVersions))]
    public async Task Accepts_an_untouched_backup_from_every_released_version(string version)
    {
        using var old = new TemporaryDatabase();
        Directory.CreateDirectory(old.DataDirectory);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "UpgradeFixtures", $"avysen-{version}.db"), old.Location.DatabasePath);
        var backup = (await old.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        using var current = await BackupStoreTests.MigratedAsync();

        await RestoreStore(current).StageAsync(backup.Path);

        await Assert.That(PendingRestore(current).Apply()).IsTrue();
    }

    public static IEnumerable<string> ReleasedVersions() =>
        Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "UpgradeFixtures"), "avysen-*.db")
            .Select(path => Path.GetFileNameWithoutExtension(path)["avysen-".Length..])
            .Order(StringComparer.Ordinal);

    [Test]
    public async Task Accepts_a_backup_with_statistics_that_sqlite_keeps_for_itself()
    {
        using var source = await BackupStoreTests.MigratedAsync();
        await FillAsync(source);
        // ANALYZE writes sqlite_stat1, as PRAGMA optimize can in a database in daily use.
        TemporaryDatabase.Execute(source.Location.DatabasePath, "ANALYZE;");
        var backup = (await source.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        using var clean = await BackupStoreTests.MigratedAsync();

        await RestoreStore(clean).StageAsync(backup.Path);

        await Assert.That(PendingRestore(clean).Apply()).IsTrue();
    }

    [Test]
    [MethodDataSource(nameof(ReleasedVersions))]
    public async Task Accepts_a_backup_whose_sql_is_written_differently(string version)
    {
        using var old = new TemporaryDatabase();
        Directory.CreateDirectory(old.DataDirectory);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "UpgradeFixtures", $"avysen-{version}.db"), old.Location.DatabasePath);
        using var folder = new TemporaryFolder();
        using var current = await BackupStoreTests.MigratedAsync();
        // Other line endings, as from another platform, with other quoting, spacing and case.
        var path = await RepackAsync(folder, old, manifest => manifest, database => TemporaryDatabase.Execute(database, """
            PRAGMA writable_schema = ON;
            UPDATE sqlite_schema SET sql = replace(replace(replace(replace(sql, char(13), ''), char(10), char(13) || char(10) || ' '), '"', '`'), ' TEXT ', '  text ')
            WHERE sql IS NOT NULL AND name NOT LIKE 'sqlite\_%' ESCAPE '\';
            PRAGMA writable_schema = OFF;
            """));

        await RestoreStore(current).StageAsync(path);

        await Assert.That(PendingRestore(current).Apply()).IsTrue();
    }

    [Test]
    [Arguments("CREATE TRIGGER \"Clear notes\" AFTER UPDATE ON Tasks BEGIN UPDATE Tasks SET Notes = NULL; END;")]
    [Arguments("CREATE VIEW \"Every title\" AS SELECT Title FROM Tasks;")]
    [Arguments("CREATE TABLE Extra (Id TEXT NOT NULL PRIMARY KEY);")]
    [Arguments("CREATE VIRTUAL TABLE Extra USING fts5(Title);")]
    [Arguments("DROP TABLE CaptureOutputs;")]
    [Arguments("DROP TABLE AreaPages;")]
    [Arguments("ALTER TABLE AreaPages ADD COLUMN Extra TEXT;")]
    [Arguments("ALTER TABLE Pages ADD COLUMN AreaId TEXT;")]
    [Arguments("ALTER TABLE Tasks ADD COLUMN Extra TEXT;")]
    [Arguments("ALTER TABLE Tasks ADD COLUMN Extra TEXT GENERATED ALWAYS AS (upper(Title)) VIRTUAL;")]
    [Arguments("ALTER TABLE Tasks RENAME COLUMN Notes TO Remarks;")]
    [Arguments("PRAGMA writable_schema = ON; UPDATE sqlite_schema SET sql = replace(sql, '\"Title\" TEXT NOT NULL', '\"Title\" BLOB NOT NULL');")]
    [Arguments("PRAGMA writable_schema = ON; UPDATE sqlite_schema SET sql = replace(sql, '\"Title\" TEXT NOT NULL', '\"Title\" TEXT NULL');")]
    public async Task Refuses_a_backup_whose_schema_was_changed_before_anything_changes(string change)
    {
        using var source = await BackupStoreTests.MigratedAsync();
        await FillAsync(source);
        TemporaryDatabase.Execute(source.Location.DatabasePath, change);
        var backup = (await source.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        using var clean = await BackupStoreTests.MigratedAsync();
        LetGo(clean);
        var before = await HashAsync(clean.Location.DatabasePath);

        var exception = await Assert.That(() => RestoreStore(clean).StageAsync(backup.Path)).Throws<BackupException>();

        await Assert.That(exception!.Message).IsEqualTo("This backup can't be restored. Its database isn't laid out the way Avysen makes one, so it may have been changed outside Avysen.");
        await Assert.That(Directory.Exists(Path.Combine(clean.DataDirectory, Data.Backups.PendingRestore.FolderName))).IsFalse();
        await Assert.That(PendingRestore(clean).Apply()).IsFalse();
        await Assert.That(await HashAsync(clean.Location.DatabasePath)).IsEquivalentTo(before);
    }

    [Test]
    public async Task Refuses_a_trigger_named_like_one_of_sqlites_own_objects()
    {
        using var folder = new TemporaryFolder();
        using var clean = await BackupStoreTests.MigratedAsync();
        // SQLite won't make a name that starts with sqlite_, but a file can be edited to hold one.
        var path = await RepackAsync(folder, clean, manifest => manifest, database => TemporaryDatabase.Execute(database, """
            CREATE TRIGGER "Placeholder" AFTER UPDATE ON Tasks BEGIN UPDATE Tasks SET Notes = NULL; END;
            PRAGMA writable_schema = ON;
            UPDATE sqlite_schema SET name = 'sqlite_hidden' WHERE name = 'Placeholder';
            PRAGMA writable_schema = OFF;
            """));

        await Assert.That(() => RestoreStore(clean).StageAsync(path)).Throws<BackupException>();

        await Assert.That(Directory.Exists(Path.Combine(clean.DataDirectory, Data.Backups.PendingRestore.FolderName))).IsFalse();
    }

    [Test]
    public async Task Refuses_a_damaged_backup_before_changing_anything()
    {
        using var source = await BackupStoreTests.MigratedAsync();
        var backup = (await source.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        var bytes = await File.ReadAllBytesAsync(backup.Path);
        bytes[bytes.Length / 2] ^= 0xFF;
        await File.WriteAllBytesAsync(backup.Path, bytes);
        using var clean = await BackupStoreTests.MigratedAsync();

        var exception = await Assert.That(() => RestoreStore(clean).StageAsync(backup.Path)).Throws<BackupException>();

        await Assert.That(exception!.Message).StartsWith("This backup can't be restored.");
        await Assert.That(Directory.Exists(Path.Combine(clean.DataDirectory, Data.Backups.PendingRestore.FolderName))).IsFalse();
        await Assert.That(PendingRestore(clean).Apply()).IsFalse();
    }

    [Test]
    public async Task Refuses_a_backup_from_a_newer_version()
    {
        using var folder = new TemporaryFolder();
        using var clean = await BackupStoreTests.MigratedAsync();
        var path = await RepackAsync(folder, clean, manifest => manifest with { SchemaVersion = "29991231000000_FromTheFuture" });

        var exception = await Assert.That(() => RestoreStore(clean).CheckAsync(path)).Throws<BackupException>();

        await Assert.That(exception!.Message).IsEqualTo("This backup can't be restored. It was made by a newer version of Avysen.");
    }

    [Test]
    public async Task Refuses_a_backup_without_an_avysen_database()
    {
        using var folder = new TemporaryFolder();
        using var clean = await BackupStoreTests.MigratedAsync();
        var path = await RepackAsync(folder, clean, manifest => manifest with { SchemaVersion = null });

        var exception = await Assert.That(() => RestoreStore(clean).CheckAsync(path)).Throws<BackupException>();

        await Assert.That(exception!.Message).IsEqualTo("This backup can't be restored. It doesn't hold an Avysen database.");
    }

    [Test]
    public async Task Refuses_a_database_that_does_not_hold_the_records_its_manifest_lists()
    {
        using var folder = new TemporaryFolder();
        using var clean = await BackupStoreTests.MigratedAsync();
        var path = await RepackAsync(folder, clean, manifest => manifest with
        {
            Records = manifest.Records.ToDictionary(count => count.Key, count => count.Key == "Tasks" ? 5 : count.Value),
        });

        await Assert.That(() => RestoreStore(clean).StageAsync(path)).Throws<BackupException>();

        await Assert.That(Directory.Exists(Path.Combine(clean.DataDirectory, Data.Backups.PendingRestore.FolderName))).IsFalse();
    }

    [Test]
    [Arguments("Tasks", """
        INSERT INTO Tasks (Id, Title, Notes, Status, Priority, AreaId, Position, CreatedAt, UpdatedAt, Revision, IsArchived)
        VALUES ('0193a000-0000-7000-8000-000000000002', 'Orphan', '', 0, 0, '0193a000-0000-7000-8000-0000000000ff', 1, 0, 0, 1, 0);
        """)]
    [Arguments("AreaPages", """
        INSERT INTO AreaPages (Id, AreaId, PageId, Kind, CreatedAt, UpdatedAt, Revision, IsArchived)
        VALUES ('0193a000-0000-7000-8000-000000000003', '0193a000-0000-7000-8000-0000000000fe', '0193a000-0000-7000-8000-0000000000ff', 0, 0, 0, 1, 0);
        """)]
    public async Task Refuses_a_database_with_broken_references(string table, string brokenRow)
    {
        using var folder = new TemporaryFolder();
        using var clean = await BackupStoreTests.MigratedAsync();
        // The manifest counts the broken row, so only the check of references can catch it.
        var path = await RepackAsync(folder, clean, manifest => manifest with
        {
            Records = manifest.Records.ToDictionary(count => count.Key, count => count.Key == table ? count.Value + 1 : count.Value),
        }, database =>
        {
            // Foreign keys are on by default, so turn them off for this connection to write a broken row.
            TemporaryDatabase.Execute(database, "PRAGMA foreign_keys = OFF;" + brokenRow);
        });

        var exception = await Assert.That(() => RestoreStore(clean).StageAsync(path)).Throws<BackupException>();

        await Assert.That(exception!.Message).IsEqualTo("This backup can't be restored. The database in it failed its checks.");
    }

    [Test]
    public async Task Says_when_the_file_cannot_be_read()
    {
        using var clean = await BackupStoreTests.MigratedAsync();

        var exception = await Assert.That(() => RestoreStore(clean).CheckAsync(Path.Combine(clean.DataDirectory, "missing.zip"))).Throws<BackupException>();

        await Assert.That(exception!.Message).IsEqualTo("The backup file couldn't be read.");
    }

    [Test]
    public async Task Swaps_in_the_staged_database_and_drops_the_old_write_ahead_log()
    {
        using var source = await BackupStoreTests.MigratedAsync();
        await new SettingsStore(source).SaveValueAsync("synthetic.from-backup", "true");
        var backup = (await source.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        using var clean = await BackupStoreTests.MigratedAsync();
        await RestoreStore(clean).StageAsync(backup.Path);
        // The host swaps before opening the database; here the test's own connections are let go first.
        LetGo(clean);
        // Write-ahead log files left by the database being replaced must not be applied to the restored one.
        await File.WriteAllTextAsync(clean.Location.DatabasePath + "-wal", "left over");
        await File.WriteAllTextAsync(clean.Location.DatabasePath + "-shm", "left over");

        PendingRestore(clean).Apply();

        await Assert.That(TemporaryDatabase.Query(clean.Location.DatabasePath, "SELECT Key FROM Settings")).IsEquivalentTo(["synthetic.from-backup"]);
        await Assert.That(TemporaryDatabase.Query(clean.Location.DatabasePath, "PRAGMA integrity_check").Single()).IsEqualTo("ok");
    }

    [Test]
    public async Task Removes_an_unfinished_restore_without_swapping_it_in()
    {
        using var clean = await BackupStoreTests.MigratedAsync();
        var staging = Directory.CreateDirectory(Path.Combine(clean.DataDirectory, Data.Backups.PendingRestore.FolderName)).FullName;
        await File.WriteAllTextAsync(Path.Combine(staging, BackupArchive.DatabaseEntry), "half written");
        // Closing the last connection moves the write-ahead log into the database, so do it before comparing.
        LetGo(clean);
        var before = await HashAsync(clean.Location.DatabasePath);

        var applied = PendingRestore(clean).Apply();

        await Assert.That(applied).IsFalse();
        await Assert.That(Directory.Exists(staging)).IsFalse();
        await Assert.That(await HashAsync(clean.Location.DatabasePath)).IsEquivalentTo(before);
    }

    [Test]
    public async Task Does_nothing_when_no_restore_is_staged()
    {
        using var clean = await BackupStoreTests.MigratedAsync();

        await Assert.That(PendingRestore(clean).Apply()).IsFalse();
    }

    private static RestoreStore RestoreStore(TemporaryDatabase database) =>
        new(database.Location, database, _expectedSchema, NullLogger<RestoreStore>.Instance);

    /// <summary>Closes the pooled connections to one database, leaving those of tests running alongside.</summary>
    private static void LetGo(TemporaryDatabase database)
    {
        using var connection = new SqliteConnection(database.Location.ConnectionString);
        SqliteConnection.ClearPool(connection);
    }

    private static PendingRestore PendingRestore(TemporaryDatabase database) =>
        new(database.Location, NullLogger<PendingRestore>.Instance);

    /// <summary>Areas, tasks with a subtask and activity, captures processed and new, and a setting: one of most things.</summary>
    private static async Task FillAsync(TemporaryDatabase database)
    {
        var areas = new AreaStore(database);
        var home = new Area { Name = "Home" };
        await areas.AddAsync(home);
        await areas.AddAsync(new Area { Name = "Garden", ParentId = home.Id });

        var tasks = new TaskStore(database);
        var mow = new WorkTask { Title = "Mow the lawn", AreaId = home.Id, DueDate = new DateOnly(2026, 12, 5), Position = 1 };
        await tasks.AddAsync(mow, []);
        await tasks.AddAsync(new WorkTask { Title = "Trim the edges", ParentId = mow.Id, Position = 1 }, []);

        var captures = new CaptureStore(database);
        await captures.AddAsync(new Capture { Text = "Buy a birthday card", Link = "https://example.com/cards" });
        var processed = new Capture { Text = "Ring the garage about the MOT" };
        await captures.AddAsync(processed);
        var task = new WorkTask { Title = "Book the MOT", Position = 2 };
        processed.State = CaptureState.Processed;
        processed.ProcessedAt = database.Time.GetUtcNow();
        await captures.ProcessAsync(processed, task, [new TaskActivity { TaskId = task.Id, Kind = TaskActivityKind.Created }]);

        await new SettingsStore(database).SaveValueAsync("capture.shortcut", "\"Control+Alt+K\"");

        var pages = new PageService(new PageStore(database), areas, database.Time);
        var house = await pages.CreateAsync("House");
        var boiler = await pages.CreateAsync("Boiler", house.Id);
        await pages.AddToAreaAsync(house, home.Id);
        await pages.HideInAreaAsync(boiler, home.Id);
    }

    /// <summary>Every row of every table, as text, table by table in a fixed order.</summary>
    internal static List<string> Dump(string databasePath)
    {
        using var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
        connection.Open();
        var tables = new List<string>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                tables.Add(reader.GetString(0));
            }
        }

        var rows = new List<string>();
        foreach (var table in tables)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT * FROM \"{table}\" ORDER BY 1";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var values = Enumerable.Range(0, reader.FieldCount)
                    .Select(i => reader.IsDBNull(i) ? "null" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture));
                rows.Add($"{table}: {string.Join(" | ", values)}");
            }
        }

        return rows;
    }

    private static async Task<byte[]> HashAsync(string path)
    {
        // SQLite may still hold the file open, which Windows allows only when sharing writes.
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return await SHA256.HashDataAsync(stream);
    }

    /// <summary>
    /// A backup of <paramref name="database"/> whose manifest, and optionally database, are changed,
    /// with checksums that match, so only the later checks can catch it.
    /// </summary>
    private static async Task<string> RepackAsync(TemporaryFolder folder, TemporaryDatabase database, Func<BackupManifest, BackupManifest> changeManifest, Action<string>? changeDatabase = null)
    {
        var backup = (await database.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        var unpacked = Path.Combine(folder.Path, "unpacked");
        var manifest = await BackupArchive.ExtractAsync(backup.Path, unpacked, CancellationToken.None);
        var databasePath = Path.Combine(unpacked, BackupArchive.DatabaseEntry);
        changeDatabase?.Invoke(databasePath);

        var changed = changeManifest(manifest) with { Files = [await BackupArchive.DescribeAsync(BackupArchive.DatabaseEntry, databasePath, CancellationToken.None)] };
        var path = Path.Combine(folder.Path, "repacked.zip");
        await BackupArchive.WriteAsync(path, changed, new Dictionary<string, string> { [BackupArchive.DatabaseEntry] = databasePath }, CancellationToken.None);
        File.Delete(backup.Path);
        return path;
    }
}
