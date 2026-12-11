using System.Security.Cryptography;
using Avysen.Core.Attachments;
using Avysen.Data.Attachments;

namespace Avysen.Data.Tests.Attachments;

/// <summary>Attachments in a real folder and database (#146).</summary>
public class AttachmentStoreTests
{
    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 1, 2, 3];

    [Test]
    public async Task Stores_a_file_under_its_sha_256_with_its_name_type_and_size_recorded()
    {
        using var database = await MigratedDatabaseAsync();
        var (service, folder) = Create(database);

        var attachment = await service.AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);

        var hash = Convert.ToHexStringLower(SHA256.HashData(_png));
        await Assert.That(attachment.Hash).IsEqualTo(hash);
        await Assert.That(await File.ReadAllBytesAsync(Path.Combine(folder.Path, hash))).IsEquivalentTo(_png);
        var found = (await service.FindAsync(attachment.Id))!;
        await Assert.That((found.Name, found.ContentType, found.Size, found.Hash)).IsEqualTo(("garden.png", "image/png", (long)_png.Length, hash));
        await Assert.That(found.Revision).IsEqualTo(1);
        await Assert.That(found.CreatedAt).IsEqualTo(database.Time.GetUtcNow());
    }

    [Test]
    public async Task Stores_a_file_added_twice_once_with_a_record_for_each_name()
    {
        using var database = await MigratedDatabaseAsync();
        var (service, folder) = Create(database);
        var bytes = "Synthetic manual text"u8.ToArray();

        var first = await service.AddAsync(new MemoryStream(bytes), "Manual.txt", "text/plain", bytes.Length);
        var second = await service.AddAsync(new MemoryStream(bytes), "Copy of manual.txt", "text/plain", bytes.Length);

        await Assert.That(second.Id).IsNotEqualTo(first.Id);
        await Assert.That(second.Hash).IsEqualTo(first.Hash);
        await Assert.That(Directory.GetFiles(folder.Path).Select(path => Path.GetFileName(path))).IsEquivalentTo([first.Hash]);
        await Assert.That((await service.FindAsync(second.Id))!.Name).IsEqualTo("Copy of manual.txt");
        await Assert.That(Directory.GetFiles(folder.IncomingPath)).IsEmpty();
    }

    [Test]
    public async Task Replaces_a_stored_file_that_no_longer_matches_its_name()
    {
        using var database = await MigratedDatabaseAsync();
        var (service, folder) = Create(database);
        var hash = Convert.ToHexStringLower(SHA256.HashData(_png));
        Directory.CreateDirectory(folder.Path);
        await File.WriteAllBytesAsync(Path.Combine(folder.Path, hash), [1, 2, 3]);

        await service.AddAsync(new MemoryStream(_png), "garden.png", null, _png.Length);

        await Assert.That(await File.ReadAllBytesAsync(Path.Combine(folder.Path, hash))).IsEquivalentTo(_png);
    }

    [Test]
    public async Task Refuses_a_file_over_100_mb_by_its_size_before_reading_it_and_by_its_bytes_as_they_come()
    {
        using var database = await MigratedDatabaseAsync();
        var (service, folder) = Create(database);
        var unread = new MemoryStream(_png);

        await Assert.That(() => service.AddAsync(unread, "film.mov", "video/quicktime", AttachmentService.MaxSize + 1)).Throws<AttachmentTooLargeException>();
        await Assert.That(unread.Position).IsEqualTo(0);

        // A size that understates the bytes is caught as they are written, and nothing is kept.
        var store = new AttachmentStore(database, folder);
        await Assert.That(() => store.WriteAsync(new MemoryStream(new byte[1025]), maxBytes: 1024)).Throws<AttachmentTooLargeException>();
        await Assert.That(Directory.GetFiles(folder.Path)).IsEmpty();
        await Assert.That(Directory.GetFiles(folder.IncomingPath)).IsEmpty();
    }

    [Test]
    public async Task Opens_a_stored_file_and_says_when_its_bytes_are_missing()
    {
        using var database = await MigratedDatabaseAsync();
        var (service, folder) = Create(database);
        var attachment = await service.AddAsync(new MemoryStream(_png), "garden.png", "image/png", _png.Length);

        await using (var content = service.OpenRead(attachment))
        {
            using var copy = new MemoryStream();
            await content!.CopyToAsync(copy);
            await Assert.That(copy.ToArray()).IsEquivalentTo(_png);
        }

        File.Delete(Path.Combine(folder.Path, attachment.Hash));
        await Assert.That(service.OpenRead(attachment)).IsNull();
        await Assert.That(await service.FindAsync(Guid.CreateVersion7())).IsNull();
    }

    [Test]
    public async Task Names_files_only_by_a_sha_256()
    {
        var folder = new AttachmentFolder("/data/attachments");

        await Assert.That(() => folder.PathOf("../avysen.db")).Throws<ArgumentException>();
        await Assert.That(() => folder.PathOf(new string('A', 64))).Throws<ArgumentException>();
        await Assert.That(folder.PathOf(new string('a', 64))).IsEqualTo(Path.Combine("/data/attachments", new string('a', 64)));
    }

    private static (AttachmentService Service, AttachmentFolder Folder) Create(TemporaryDatabase database)
    {
        var folder = AttachmentFolder.InDirectory(database.DataDirectory);
        return (new AttachmentService(new AttachmentStore(database, folder)), folder);
    }

    private static async Task<TemporaryDatabase> MigratedDatabaseAsync()
    {
        var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        return database;
    }
}
