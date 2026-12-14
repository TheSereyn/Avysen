using Avysen.Core.Backups;
using Avysen.Data.Backups;
using Avysen.Data.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Tests.Backups;

public class BackupStoreTests
{
    [Test]
    public async Task Writes_a_checked_archive_with_a_manifest()
    {
        using var database = await MigratedAsync();
        await new SettingsStore(database).SaveValueAsync("synthetic.setting", "\"one\"");
        var store = database.CreateBackupStore();

        var backup = (await store.CreateAsync(BackupKind.Manual)).Backup;

        await Assert.That(backup.Path).IsEqualTo(Path.Combine(database.BackupDirectory, "avysen-backup-20261203T093000Z-manual.zip"));
        await Assert.That(backup.CreatedAt).IsEqualTo(new DateTimeOffset(2026, 12, 3, 9, 30, 0, TimeSpan.Zero));
        await Assert.That(backup.Kind).IsEqualTo(BackupKind.Manual);
        await Assert.That(backup.Size).IsEqualTo(new FileInfo(backup.Path).Length);

        var manifest = await BackupArchive.VerifyAsync(backup.Path, CancellationToken.None);
        await using var context = database.CreateDbContext();
        await Assert.That(manifest.Format).IsEqualTo(1);
        await Assert.That(manifest.Kind).IsEqualTo("manual");
        await Assert.That(manifest.AppVersion).IsEqualTo(TemporaryDatabase.AppVersion);
        await Assert.That(manifest.SchemaVersion).IsEqualTo(context.Database.GetMigrations().Last());
        await Assert.That(manifest.Records["Settings"]).IsEqualTo(1);
        await Assert.That(manifest.Records.ContainsKey("Tasks")).IsTrue();
        await Assert.That(manifest.Records.ContainsKey("__EFMigrationsHistory")).IsFalse();
        await Assert.That(manifest.Files.Select(file => file.Path)).IsEquivalentTo([BackupArchive.DatabaseEntry]);
        await Assert.That(manifest.Files.Single().Sha256).Matches("^[0-9a-f]{64}$");
    }

    [Test]
    public async Task Includes_changes_still_in_the_write_ahead_log()
    {
        using var database = await MigratedAsync();
        // With automatic checkpoints off and the connection held open, the change stays in the write-ahead log.
        await using var holding = new SqliteConnection(database.Location.ConnectionString);
        await holding.OpenAsync();
        await using (var command = holding.CreateCommand())
        {
            command.CommandText = """
                PRAGMA wal_autocheckpoint = 0;
                INSERT INTO Settings (Id, Key, Value, CreatedAt, UpdatedAt, Revision, IsArchived)
                VALUES ('0193a000-0000-7000-8000-000000000001', 'synthetic.wal', 'true', 0, 0, 1, 0);
                """;
            await command.ExecuteNonQueryAsync();
        }

        await Assert.That(new FileInfo(database.Location.DatabasePath + "-wal").Length).IsGreaterThan(0);
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "PRAGMA journal_mode").Single()).IsEqualTo("wal");

        var backup = (await database.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;

        var unpacked = await UnpackAsync(database, backup);
        await Assert.That(TemporaryDatabase.Query(unpacked, "SELECT Key FROM Settings")).IsEquivalentTo(["synthetic.wal"]);
    }

    [Test]
    public async Task Numbers_a_second_backup_taken_in_the_same_second()
    {
        using var database = await MigratedAsync();
        var store = database.CreateBackupStore();

        var first = (await store.CreateAsync(BackupKind.Manual)).Backup;
        database.Time.Advance(TimeSpan.FromMilliseconds(400));
        var second = (await store.CreateAsync(BackupKind.Manual)).Backup;

        await Assert.That(Path.GetFileName(first.Path)).IsEqualTo("avysen-backup-20261203T093000Z-manual.zip");
        await Assert.That(Path.GetFileName(second.Path)).IsEqualTo("avysen-backup-20261203T093000Z-manual-2.zip");
    }

    [Test]
    public async Task Leaves_only_the_archive_in_the_backup_folder()
    {
        using var database = await MigratedAsync();
        await new SettingsStore(database).SaveValueAsync("synthetic.setting", "\"one\"");

        var backup = (await database.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;

        await Assert.That(Directory.GetFiles(database.BackupDirectory)).IsEquivalentTo([backup.Path]);
    }

    [Test]
    public async Task Leaves_nothing_behind_when_the_backup_fails()
    {
        using var database = await MigratedAsync();
        Directory.CreateDirectory(database.BackupDirectory);
        // The database's own name is taken by a folder in the backup folder, so the copy can't be written.
        Directory.CreateDirectory(Path.Combine(database.BackupDirectory, "avysen-backup-20261203T093000Z-manual.db.partial"));

        await Assert.That(() => database.CreateBackupStore().CreateAsync(BackupKind.Manual)).Throws<BackupException>();

        await Assert.That(Directory.GetFiles(database.BackupDirectory)).IsEmpty();
    }

    [Test]
    public async Task Copies_a_backup_and_checks_the_copy()
    {
        using var database = await MigratedAsync();
        var store = database.CreateBackupStore();
        var backup = (await store.CreateAsync(BackupKind.Daily)).Backup;
        var second = Directory.CreateDirectory(Path.Combine(database.DataDirectory, "second")).FullName;

        var copy = await store.CopyAsync(backup, second);

        await Assert.That(copy).IsEqualTo(backup with { Path = Path.Combine(second, Path.GetFileName(backup.Path)) });
        await Assert.That(await File.ReadAllBytesAsync(copy.Path)).IsEquivalentTo(await File.ReadAllBytesAsync(backup.Path));
        await Assert.That(Directory.GetFiles(second)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Reports_a_copy_to_a_folder_that_is_gone()
    {
        using var database = await MigratedAsync();
        var store = database.CreateBackupStore();
        var backup = (await store.CreateAsync(BackupKind.Daily)).Backup;

        await Assert.That(() => store.CopyAsync(backup, Path.Combine(database.DataDirectory, "missing"))).Throws<BackupException>();
    }

    [Test]
    public async Task Lists_backups_newest_first_and_ignores_other_files()
    {
        using var database = await MigratedAsync();
        var store = database.CreateBackupStore();
        var older = (await store.CreateAsync(BackupKind.Daily)).Backup;
        database.Time.Advance(TimeSpan.FromDays(1));
        var newer = (await store.CreateAsync(BackupKind.Manual)).Backup;
        await File.WriteAllTextAsync(Path.Combine(database.BackupDirectory, "avysen-before-migration-20261101T090000Z.db"), "");
        await File.WriteAllTextAsync(Path.Combine(database.BackupDirectory, "avysen-backup-20261205T090000Z-daily.zip.partial"), "");
        await File.WriteAllTextAsync(Path.Combine(database.BackupDirectory, "notes.zip"), "");

        await Assert.That(store.List(database.BackupDirectory)).IsEquivalentTo([newer, older]);
        await Assert.That(store.List(Path.Combine(database.DataDirectory, "missing"))).IsEmpty();
    }

    [Test]
    public async Task Deletes_a_backup()
    {
        using var database = await MigratedAsync();
        var store = database.CreateBackupStore();
        var backup = (await store.CreateAsync(BackupKind.Daily)).Backup;

        store.Delete(backup);

        await Assert.That(File.Exists(backup.Path)).IsFalse();
    }

    [Test]
    public async Task Reports_a_backup_it_cannot_delete()
    {
        using var database = await MigratedAsync();
        var store = database.CreateBackupStore();
        var backup = (await store.CreateAsync(BackupKind.Daily)).Backup;

        // Held open without sharing on Windows, as a sync client might; a read-only folder elsewhere.
        await using var held = OperatingSystem.IsWindows() ? new FileStream(backup.Path, FileMode.Open, FileAccess.Read, FileShare.None) : null;
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(database.BackupDirectory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        try
        {
            await Assert.That(() => store.Delete(backup)).Throws<BackupException>();
            await Assert.That(File.Exists(backup.Path)).IsTrue();
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(database.BackupDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
    }

    [Test]
    public async Task Reports_a_folder_it_cannot_read()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var database = await MigratedAsync();
        var store = database.CreateBackupStore();
        await store.CreateAsync(BackupKind.Daily);
        File.SetUnixFileMode(database.BackupDirectory, UnixFileMode.None);

        try
        {
            await Assert.That(() => store.List(database.BackupDirectory)).Throws<BackupException>();
        }
        finally
        {
            File.SetUnixFileMode(database.BackupDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    internal static async Task<TemporaryDatabase> MigratedAsync()
    {
        var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        return database;
    }

    private static async Task<string> UnpackAsync(TemporaryDatabase database, Backup backup)
    {
        var folder = Path.Combine(database.DataDirectory, "unpacked");
        await BackupArchive.ExtractAsync(backup.Path, folder, CancellationToken.None);
        return Path.Combine(folder, BackupArchive.DatabaseEntry);
    }
}
