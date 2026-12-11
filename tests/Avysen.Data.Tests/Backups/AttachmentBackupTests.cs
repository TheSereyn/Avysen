using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Avysen.Core.Attachments;
using Avysen.Core.Backups;
using Avysen.Core.Settings;
using Avysen.Core.Time;
using Avysen.Data.Attachments;
using Avysen.Data.Backups;
using Avysen.Data.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Avysen.Data.Tests.Backups;

/// <summary>Attachments in backups and restores (#148).</summary>
public class AttachmentBackupTests
{
    // Shared like the host's, so the expected schemas are built once for the whole class.
    private static readonly ExpectedSchema _expectedSchema = new(TimeProvider.System);

    // A PNG's signature, then bytes that would compress well if they were compressed again.
    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[4096]];
    private static readonly byte[] _text = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("Synthetic boiler manual. ", 400)));

    [Test]
    public async Task Backs_up_each_attachment_once_with_its_size_and_sha_256_without_compressing_what_already_is()
    {
        using var database = await BackupStoreTests.MigratedAsync();
        var attachments = Attachments(database);
        var picture = await attachments.AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);
        var manual = await attachments.AddAsync(new MemoryStream(_text), "manual.txt", "text/plain", _text.Length);
        await attachments.AddAsync(new MemoryStream(_text), "manual copy.txt", "text/plain", _text.Length);

        var backup = (await database.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;

        var manifest = await BackupArchive.VerifyAsync(backup.Path, CancellationToken.None);
        await Assert.That(manifest.Files.Select(file => file.Path)).IsEquivalentTo(
            [BackupArchive.DatabaseEntry, $"attachments/{picture.Hash}", $"attachments/{manual.Hash}"]);
        await Assert.That(manifest.Files.Single(file => file.Path == $"attachments/{picture.Hash}")).IsEqualTo(new BackupFile($"attachments/{picture.Hash}", _png.Length, picture.Hash));
        await Assert.That(manifest.Files.Single(file => file.Path == $"attachments/{manual.Hash}")).IsEqualTo(new BackupFile($"attachments/{manual.Hash}", _text.Length, manual.Hash));
        await using var zip = await ZipFile.OpenReadAsync(backup.Path);
        var stored = zip.GetEntry($"attachments/{picture.Hash}")!;
        var compressed = zip.GetEntry($"attachments/{manual.Hash}")!;
        await Assert.That(stored.CompressedLength).IsEqualTo(stored.Length);
        await Assert.That(compressed.CompressedLength).IsLessThan(compressed.Length / 10);
    }

    [Test]
    public async Task Leaves_out_an_attachment_whose_file_is_missing_or_damaged_and_still_backs_up()
    {
        using var database = await BackupStoreTests.MigratedAsync();
        var attachments = Attachments(database);
        var missing = await attachments.AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);
        var damaged = await attachments.AddAsync(new MemoryStream(_text), "manual.txt", "text/plain", _text.Length);
        var folder = AttachmentFolder.InDirectory(database.DataDirectory);
        File.Delete(folder.PathOf(missing.Hash));
        await File.WriteAllTextAsync(folder.PathOf(damaged.Hash), "changed");

        var (backup, left) = await database.CreateBackupStore().CreateAsync(BackupKind.Manual);

        await Assert.That(left).IsEqualTo(2);
        var manifest = await BackupArchive.VerifyAsync(backup.Path, CancellationToken.None);
        await Assert.That(manifest.Files.Select(file => file.Path)).IsEquivalentTo([BackupArchive.DatabaseEntry]);
        await Assert.That(manifest.AttachmentsLeftOut).IsFalse();
    }

    [Test]
    public async Task Restores_into_a_clean_data_directory_with_every_row_and_every_attachment()
    {
        using var source = await BackupStoreTests.MigratedAsync();
        var attachments = Attachments(source);
        await attachments.AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);
        await attachments.AddAsync(new MemoryStream(_text), "manual.txt", "text/plain", _text.Length);
        var backup = (await source.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        // A clean install, holding an attachment of its own that the restore replaces.
        using var clean = await BackupStoreTests.MigratedAsync();
        await Attachments(clean).AddAsync(new MemoryStream("Only here"u8.ToArray()), "other.txt", "text/plain", 9);

        await RestoreStore(clean).StageAsync(backup.Path);
        await Assert.That(PendingRestore(clean).Apply()).IsTrue();

        await Assert.That(await clean.CreateMigrator().MigrateAsync()).IsNull();
        await Assert.That(RestoreStoreTests.Dump(clean.Location.DatabasePath)).IsEquivalentTo(RestoreStoreTests.Dump(source.Location.DatabasePath));
        await Assert.That(await HashesAsync(clean)).IsEquivalentTo(await HashesAsync(source));
        await Assert.That(Directory.Exists(Path.Combine(clean.DataDirectory, Data.Backups.PendingRestore.FolderName))).IsFalse();
    }

    [Test]
    public async Task Leaves_attachments_out_when_asked_and_says_so_in_the_manifest_the_name_and_the_list()
    {
        using var database = await BackupStoreTests.MigratedAsync();
        var picture = await Attachments(database).AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);
        // Not asked for, so it isn't missed either.
        File.Delete(AttachmentFolder.InDirectory(database.DataDirectory).PathOf(picture.Hash));
        var store = database.CreateBackupStore();

        var (backup, left) = await store.CreateAsync(BackupKind.Daily, includeAttachments: false);

        await Assert.That(left).IsEqualTo(0);
        await Assert.That(Path.GetFileName(backup.Path)).IsEqualTo("avysen-backup-20261203T093000Z-daily-without-attachments.zip");
        await Assert.That(store.List(store.Folder)).IsEquivalentTo([backup]);
        await Assert.That(backup.AttachmentsLeftOut).IsTrue();
        var manifest = await BackupArchive.VerifyAsync(backup.Path, CancellationToken.None);
        await Assert.That(manifest.AttachmentsLeftOut).IsTrue();
        await Assert.That(manifest.Files.Select(file => file.Path)).IsEquivalentTo([BackupArchive.DatabaseEntry]);
        await Assert.That((await RestoreStore(database).CheckAsync(backup.Path)).AttachmentsLeftOut).IsTrue();
    }

    [Test]
    public async Task Restoring_a_backup_without_attachments_keeps_those_there_now()
    {
        using var database = await BackupStoreTests.MigratedAsync();
        await Attachments(database).AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);
        var (backup, _) = await database.CreateBackupStore().CreateAsync(BackupKind.Manual, includeAttachments: false);
        await Attachments(database).AddAsync(new MemoryStream(_text), "manual.txt", "text/plain", _text.Length);
        var files = await HashesAsync(database);

        await RestoreStore(database).StageAsync(backup.Path);
        await Assert.That(PendingRestore(database).Apply()).IsTrue();

        await Assert.That(await HashesAsync(database)).IsEquivalentTo(files);
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Name FROM Attachments")).IsEquivalentTo(["garden.png"]);
    }

    [Test]
    public async Task Restores_a_backup_without_attachments_into_a_clean_data_directory_where_they_are_then_missing()
    {
        using var source = await BackupStoreTests.MigratedAsync();
        await Attachments(source).AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);
        var (backup, _) = await source.CreateBackupStore().CreateAsync(BackupKind.Manual, includeAttachments: false);
        using var clean = await BackupStoreTests.MigratedAsync();

        await RestoreStore(clean).StageAsync(backup.Path);
        await Assert.That(PendingRestore(clean).Apply()).IsTrue();

        await Assert.That(await clean.CreateMigrator().MigrateAsync()).IsNull();
        await Assert.That(RestoreStoreTests.Dump(clean.Location.DatabasePath)).IsEquivalentTo(RestoreStoreTests.Dump(source.Location.DatabasePath));
        var (_, missing) = await clean.CreateBackupStore().CreateAsync(BackupKind.Manual);
        await Assert.That(missing).IsEqualTo(1);
    }

    [Test]
    public async Task The_backup_taken_before_a_restore_undoes_it_with_attachments_left_out()
    {
        using var database = await BackupStoreTests.MigratedAsync();
        var settings = new SettingsService(new SettingsStore(database));
        using var backups = new BackupService(database.CreateBackupStore(), settings, new UserClock(database.Time));
        await backups.SetIncludeAttachmentsAsync(false);
        var old = (await backups.BackUpAsync(BackupKind.Manual)).Backup;
        await Assert.That(old.AttachmentsLeftOut).IsTrue();
        // Added since, so restoring leaves its file with no record, and housekeeping removes it.
        var attachments = Attachments(database);
        await attachments.AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);
        var rows = RestoreStoreTests.Dump(database.Location.DatabasePath);
        var files = await HashesAsync(database);
        var restore = new RestoreService(RestoreStore(database), backups, new AppRestart());

        await restore.RestoreAsync(old.Path);
        await Assert.That(PendingRestore(database).Apply()).IsTrue();
        database.Time.Advance(TimeSpan.FromDays(2));
        await new AttachmentCleanup(new AttachmentStore(database, AttachmentFolder.InDirectory(database.DataDirectory), database.Time), database.Time).RunAsync();
        await Assert.That(await HashesAsync(database)).IsEmpty();

        var before = backups.List().Single(backup => backup.Kind == BackupKind.BeforeRestore);
        await Assert.That(before.AttachmentsLeftOut).IsFalse();
        await restore.RestoreAsync(before.Path);
        await Assert.That(PendingRestore(database).Apply()).IsTrue();

        await Assert.That(await HashesAsync(database)).IsEquivalentTo(files);
        await Assert.That(RestoreStoreTests.Dump(database.Location.DatabasePath)).IsEquivalentTo(rows);
    }

    [Test]
    public async Task Reads_a_manifest_from_before_attachments_could_be_left_out_as_leaving_none_out()
    {
        using var folder = new TemporaryFolder();
        using var source = await BackupStoreTests.MigratedAsync();
        await Attachments(source).AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);
        var (backup, _) = await source.CreateBackupStore().CreateAsync(BackupKind.Manual);
        // The same archive, with the manifest as it was written before this property.
        await using (var zip = await ZipFile.OpenAsync(backup.Path, ZipArchiveMode.Update))
        {
            var entry = zip.GetEntry(BackupManifest.FileName)!;
            JsonNode json;
            await using (var stream = await entry.OpenAsync())
            {
                json = (await JsonNode.ParseAsync(stream))!;
            }

            await Assert.That(json.AsObject().Remove("attachmentsLeftOut")).IsTrue();
            entry.Delete();
            await using var written = await zip.CreateEntry(BackupManifest.FileName).OpenAsync();
            await written.WriteAsync(Encoding.UTF8.GetBytes(json.ToJsonString()));
        }

        using var clean = await BackupStoreTests.MigratedAsync();
        await Attachments(clean).AddAsync(new MemoryStream(_text), "manual.txt", "text/plain", _text.Length);

        await Assert.That((await RestoreStore(clean).CheckAsync(backup.Path)).AttachmentsLeftOut).IsFalse();
        await RestoreStore(clean).StageAsync(backup.Path);
        await Assert.That(PendingRestore(clean).Apply()).IsTrue();

        await Assert.That(await HashesAsync(clean)).IsEquivalentTo(await HashesAsync(source));
    }

    [Test]
    public async Task Refuses_a_backup_holding_attachments_its_manifest_says_were_left_out()
    {
        using var folder = new TemporaryFolder();
        using var source = await BackupStoreTests.MigratedAsync();
        var picture = await Attachments(source).AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);
        var (backup, _) = await source.CreateBackupStore().CreateAsync(BackupKind.Manual);
        var unpacked = Path.Combine(folder.Path, "unpacked");
        var manifest = await BackupArchive.ExtractAsync(backup.Path, unpacked, CancellationToken.None);
        var repacked = Path.Combine(folder.Path, "repacked.zip");
        var entries = new[] { BackupArchive.DatabaseEntry, $"attachments/{picture.Hash}" };
        await BackupArchive.WriteAsync(repacked, manifest with { AttachmentsLeftOut = true }, entries.ToDictionary(entry => entry, entry => Path.Combine(unpacked, entry)), CancellationToken.None);

        await Assert.That(() => RestoreStore(source).CheckAsync(repacked)).Throws<BackupException>().WithMessageContaining("its manifest says were left out");
    }

    [Test]
    [MethodDataSource(typeof(RestoreStoreTests), nameof(RestoreStoreTests.ReleasedVersions))]
    public async Task Restores_a_backup_from_before_attachments_with_none(string version)
    {
        using var old = new TemporaryDatabase();
        Directory.CreateDirectory(old.DataDirectory);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "UpgradeFixtures", $"avysen-{version}.db"), old.Location.DatabasePath);
        var backup = (await old.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        using var current = await BackupStoreTests.MigratedAsync();
        await Attachments(current).AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);

        await RestoreStore(current).StageAsync(backup.Path);
        await Assert.That(PendingRestore(current).Apply()).IsTrue();

        await Assert.That(Directory.GetFileSystemEntries(AttachmentFolder.InDirectory(current.DataDirectory).Path)).IsEmpty();
        // It upgrades, with a backup first, and has no attachment records.
        await Assert.That(await current.CreateMigrator().MigrateAsync()).IsNotNull();
        await Assert.That(TemporaryDatabase.Query(current.Location.DatabasePath, "SELECT COUNT(*) FROM Attachments")).IsEquivalentTo(["0"]);
    }

    [Test]
    [Arguments("notes.txt")]
    [Arguments("attachments/notes.txt")]
    [Arguments("attachments/incoming/upload")]
    [Arguments("attachments/0000000000000000000000000000000000000000000000000000000000000000")]
    public async Task Refuses_a_backup_holding_a_file_avysen_doesn_t_make_before_anything_changes(string path)
    {
        using var folder = new TemporaryFolder();
        using var source = await BackupStoreTests.MigratedAsync();
        var backup = (await source.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        var unpacked = Path.Combine(folder.Path, "unpacked");
        var manifest = await BackupArchive.ExtractAsync(backup.Path, unpacked, CancellationToken.None);
        var extra = Path.Combine(folder.Path, "extra");
        await File.WriteAllTextAsync(extra, "Not Avysen's");
        var repacked = Path.Combine(folder.Path, "repacked.zip");
        await BackupArchive.WriteAsync(repacked, manifest with { Files = [.. manifest.Files, await BackupArchive.DescribeAsync(path, extra, CancellationToken.None)] },
            new Dictionary<string, string> { [BackupArchive.DatabaseEntry] = Path.Combine(unpacked, BackupArchive.DatabaseEntry), [path] = extra }, CancellationToken.None);
        using var current = await BackupStoreTests.MigratedAsync();
        var mine = await Attachments(current).AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);

        await Assert.That(() => RestoreStore(current).CheckAsync(repacked)).Throws<BackupException>().WithMessageContaining("holds files Avysen doesn't make");
        await Assert.That(() => RestoreStore(current).StageAsync(repacked)).Throws<BackupException>();

        await Assert.That(PendingRestore(current).Apply()).IsFalse();
        await Assert.That(File.Exists(AttachmentFolder.InDirectory(current.DataDirectory).PathOf(mine.Hash))).IsTrue();
    }

    [Test]
    public async Task Finishes_a_swap_stopped_after_moving_the_old_attachments_away()
    {
        using var source = await BackupStoreTests.MigratedAsync();
        await Attachments(source).AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);
        var backup = (await source.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        using var current = await BackupStoreTests.MigratedAsync();
        await Attachments(current).AddAsync(new MemoryStream(_text), "manual.txt", "text/plain", _text.Length);
        await RestoreStore(current).StageAsync(backup.Path);
        var staging = Data.Backups.PendingRestore.StagingFolder(current.Location);
        Directory.Move(AttachmentFolder.InDirectory(current.DataDirectory).Path, Path.Combine(staging, Data.Backups.PendingRestore.PreviousAttachments));

        await Assert.That(PendingRestore(current).Apply()).IsTrue();

        await Assert.That(await HashesAsync(current)).IsEquivalentTo(await HashesAsync(source));
    }

    [Test]
    public async Task Finishes_a_swap_stopped_after_moving_the_restored_attachments_in()
    {
        using var source = await BackupStoreTests.MigratedAsync();
        await Attachments(source).AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);
        var backup = (await source.CreateBackupStore().CreateAsync(BackupKind.Manual)).Backup;
        using var current = await BackupStoreTests.MigratedAsync();
        await Attachments(current).AddAsync(new MemoryStream(_text), "manual.txt", "text/plain", _text.Length);
        await RestoreStore(current).StageAsync(backup.Path);
        var staging = Data.Backups.PendingRestore.StagingFolder(current.Location);
        var live = AttachmentFolder.InDirectory(current.DataDirectory).Path;
        Directory.Move(live, Path.Combine(staging, Data.Backups.PendingRestore.PreviousAttachments));
        Directory.Move(Path.Combine(staging, BackupArchive.AttachmentsFolder), live);

        await Assert.That(PendingRestore(current).Apply()).IsTrue();

        await Assert.That(await HashesAsync(current)).IsEquivalentTo(await HashesAsync(source));
        await Assert.That(RestoreStoreTests.Dump(current.Location.DatabasePath)).IsEquivalentTo(RestoreStoreTests.Dump(source.Location.DatabasePath));
    }

    [Test]
    [Arguments(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, true)]
    [Arguments(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, true)]
    [Arguments(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 }, true)]
    [Arguments(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D }, true)]
    [Arguments(new byte[] { 0x50, 0x4B, 0x03, 0x04 }, true)]
    [Arguments(new byte[] { 0x1F, 0x8B, 0x08 }, true)]
    [Arguments(new byte[] { 0, 0, 0, 0x20, 0x66, 0x74, 0x79, 0x70 }, true)]
    [Arguments(new byte[] { 0x53, 0x51, 0x4C, 0x69, 0x74, 0x65 }, false)]
    [Arguments(new byte[] { 0x3C, 0x73, 0x76, 0x67 }, false)]
    [Arguments(new byte[] { }, false)]
    public async Task Knows_files_that_are_already_compressed_by_their_first_bytes(byte[] header, bool compressed)
    {
        await Assert.That(BackupArchive.IsCompressed(header)).IsEqualTo(compressed);
    }

    private static AttachmentService Attachments(TemporaryDatabase database) =>
        new(new AttachmentStore(database, AttachmentFolder.InDirectory(database.DataDirectory), database.Time));

    /// <summary>The SHA-256 of every file in a data directory's attachments folder, read from the bytes.</summary>
    private static async Task<List<string>> HashesAsync(TemporaryDatabase database)
    {
        var hashes = new List<string>();
        foreach (var path in Directory.GetFiles(AttachmentFolder.InDirectory(database.DataDirectory).Path))
        {
            await using var file = File.OpenRead(path);
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file));
            await Assert.That(Path.GetFileName(path)).IsEqualTo(hash);
            hashes.Add(hash);
        }

        return hashes;
    }

    private static RestoreStore RestoreStore(TemporaryDatabase database) =>
        new(database.Location, database, _expectedSchema, NullLogger<RestoreStore>.Instance);

    private static PendingRestore PendingRestore(TemporaryDatabase database)
    {
        // Close this database's pooled connections, as the host has none open when it swaps the file at start.
        using (var connection = new SqliteConnection(database.Location.ConnectionString))
        {
            SqliteConnection.ClearPool(connection);
        }

        return new(database.Location, NullLogger<PendingRestore>.Instance);
    }
}
