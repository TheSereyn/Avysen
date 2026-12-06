using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Avysen.Core.Backups;
using Avysen.Data.Backups;

namespace Avysen.Data.Tests.Backups;

/// <summary>An archive chosen for restore may come from anywhere, so each way it can be wrong is refused.</summary>
public class BackupArchiveTests
{
    private static readonly byte[] _database = Encoding.UTF8.GetBytes("synthetic database bytes");

    [Test]
    public async Task Accepts_an_archive_that_matches_its_manifest()
    {
        using var folder = new TemporaryFolder();
        var path = Write(folder, Manifest(), (BackupArchive.DatabaseEntry, _database));

        var manifest = await BackupArchive.VerifyAsync(path, CancellationToken.None);

        await Assert.That(manifest.Kind).IsEqualTo("manual");
    }

    [Test]
    public async Task Extracts_the_checked_files()
    {
        using var folder = new TemporaryFolder();
        var path = Write(folder, Manifest(), (BackupArchive.DatabaseEntry, _database));

        await BackupArchive.ExtractAsync(path, Path.Combine(folder.Path, "out"), CancellationToken.None);

        await Assert.That(await File.ReadAllBytesAsync(Path.Combine(folder.Path, "out", BackupArchive.DatabaseEntry))).IsEquivalentTo(_database);
    }

    [Test]
    public async Task Refuses_a_file_that_is_not_a_zip()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "not.zip");
        await File.WriteAllTextAsync(path, "plain text");

        await Refused(path, "The file isn't a backup archive.");
    }

    [Test]
    public async Task Refuses_an_archive_without_a_manifest()
    {
        using var folder = new TemporaryFolder();
        var path = Write(folder, manifest: null, (BackupArchive.DatabaseEntry, _database));

        await Refused(path, "The file isn't a backup archive: it has no manifest.");
    }

    [Test]
    public async Task Refuses_a_file_that_does_not_match_its_checksum()
    {
        using var folder = new TemporaryFolder();
        var tampered = (byte[])_database.Clone();
        tampered[0] ^= 1;
        var path = Write(folder, Manifest(), (BackupArchive.DatabaseEntry, tampered));

        await Refused(path, "A file in the backup doesn't match its checksum.");
    }

    [Test]
    public async Task Refuses_a_file_of_the_wrong_size()
    {
        using var folder = new TemporaryFolder();
        var path = Write(folder, Manifest(), (BackupArchive.DatabaseEntry, [.. _database, 0]));

        await Refused(path, "A file in the backup isn't the size its manifest says.");
    }

    [Test]
    public async Task Refuses_a_file_the_manifest_does_not_list()
    {
        using var folder = new TemporaryFolder();
        var path = Write(folder, Manifest(), (BackupArchive.DatabaseEntry, _database), ("extra.txt", [1]));

        await Refused(path, "The backup holds files its manifest doesn't list.");
    }

    [Test]
    public async Task Refuses_a_listed_file_that_is_missing()
    {
        using var folder = new TemporaryFolder();
        var path = Write(folder, Manifest());

        await Refused(path, "The backup holds files its manifest doesn't list.");
    }

    [Test]
    [Arguments("../avysen.db")]
    [Arguments("/etc/avysen.db")]
    [Arguments("folder/../../avysen.db")]
    [Arguments("C:\\avysen.db")]
    public async Task Refuses_a_path_outside_the_archive(string unsafePath)
    {
        using var folder = new TemporaryFolder();
        var manifest = Manifest() with { Files = [Describe(BackupArchive.DatabaseEntry, _database), Describe(unsafePath, [1])] };
        var path = Write(folder, manifest, (BackupArchive.DatabaseEntry, _database), (unsafePath, [1]));

        await Refused(path, "The backup's manifest doesn't list its files properly.");
    }

    [Test]
    public async Task Refuses_an_archive_without_a_database()
    {
        using var folder = new TemporaryFolder();
        var manifest = Manifest() with { Files = [Describe("other.db", _database)] };
        var path = Write(folder, manifest, ("other.db", _database));

        await Refused(path, "The backup's manifest doesn't list its files properly.");
    }

    [Test]
    public async Task Refuses_a_newer_format()
    {
        using var folder = new TemporaryFolder();
        var path = Write(folder, Manifest() with { Format = BackupManifest.CurrentFormat + 1 }, (BackupArchive.DatabaseEntry, _database));

        await Refused(path, "The backup was made by a newer version of Avysen.");
    }

    [Test]
    public async Task Refuses_a_manifest_it_cannot_read()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "odd.zip");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(archive.CreateEntry(BackupManifest.FileName).Open());
            writer.Write("""{"format":1,"format":2}""");
        }

        await Refused(path, "The backup's manifest can't be read.");
    }

    private static async Task Refused(string path, string reason)
    {
        var exception = await Assert.That(() => BackupArchive.VerifyAsync(path, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(exception!.Message).IsEqualTo(reason);
    }

    private static BackupManifest Manifest() => new(
        BackupManifest.CurrentFormat,
        BackupNames.KindName(BackupKind.Manual),
        new DateTimeOffset(2026, 12, 3, 9, 30, 0, TimeSpan.Zero),
        "0.0.0-test",
        "20261205215439_AddCaptures",
        new Dictionary<string, long> { ["Tasks"] = 3 },
        [Describe(BackupArchive.DatabaseEntry, _database)]);

    private static BackupFile Describe(string path, byte[] bytes) =>
        new(path, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));

    private static string Write(TemporaryFolder folder, BackupManifest? manifest, params (string Name, byte[] Bytes)[] files)
    {
        var path = Path.Combine(folder.Path, $"{Guid.NewGuid():N}.zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        if (manifest is not null)
        {
            using var writer = new StreamWriter(archive.CreateEntry(BackupManifest.FileName).Open());
            writer.Write(manifest.ToJson());
        }

        foreach (var (name, bytes) in files)
        {
            using var stream = archive.CreateEntry(name).Open();
            stream.Write(bytes);
        }

        return path;
    }
}

internal sealed class TemporaryFolder : IDisposable
{
    public string Path { get; } = Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "avysen-tests", Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
