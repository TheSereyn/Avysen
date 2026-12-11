using System.Security.Cryptography;
using System.Text;
using Avysen.Core.Attachments;
using Avysen.Core.Pages;
using Avysen.Data.Attachments;
using Avysen.Data.Pages;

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
        var store = new AttachmentStore(database, folder, database.Time);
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

    [Test]
    public async Task Cleaning_up_removes_files_and_records_no_page_uses_once_they_are_a_day_old()
    {
        using var database = await MigratedDatabaseAsync();
        var (service, folder) = Create(database);
        var store = new AttachmentStore(database, folder, database.Time);
        var inPage = await AddAsync(service, "In a page");
        var inTrash = await AddAsync(service, "In a page in the trash");
        var unused = await AddAsync(service, "Never saved");
        await LinkAsync(database, inPage.Id, pageDeleted: false);
        await LinkAsync(database, inTrash.Id, pageDeleted: true);
        Directory.CreateDirectory(folder.IncomingPath);
        await File.WriteAllTextAsync(Path.Combine(folder.IncomingPath, "interrupted"), "partial");
        File.SetLastWriteTimeUtc(Path.Combine(folder.IncomingPath, "interrupted"), database.Time.GetUtcNow().UtcDateTime);
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "notes.txt"), "Not Avysen's");
        var cleanup = new AttachmentCleanup(store, database.Time);

        // Nothing is a day old yet.
        await Assert.That(await cleanup.RunAsync()).IsEqualTo(new AttachmentCleanupResult(0, 0));

        database.Time.Advance(TimeSpan.FromHours(25));
        var result = await cleanup.RunAsync();

        await Assert.That(result).IsEqualTo(new AttachmentCleanupResult(1, 2));
        await Assert.That(await service.FindAsync(unused.Id)).IsNull();
        await Assert.That(File.Exists(Path.Combine(folder.Path, unused.Hash))).IsFalse();
        await Assert.That(await service.FindAsync(inPage.Id)).IsNotNull();
        await Assert.That(File.Exists(Path.Combine(folder.Path, inPage.Hash))).IsTrue();
        await Assert.That(await service.FindAsync(inTrash.Id)).IsNotNull();
        await Assert.That(File.Exists(Path.Combine(folder.Path, inTrash.Hash))).IsTrue();
        await Assert.That(Directory.GetFiles(folder.IncomingPath)).IsEmpty();
        await Assert.That(File.Exists(Path.Combine(folder.Path, "notes.txt"))).IsTrue();
    }

    [Test]
    public async Task Adding_bytes_already_stored_keeps_their_file_from_cleaning_up_for_another_day()
    {
        using var database = await MigratedDatabaseAsync();
        var (service, folder) = Create(database);
        var cleanup = new AttachmentCleanup(new AttachmentStore(database, folder, database.Time), database.Time);
        var first = await AddAsync(service, "Same bytes");
        database.Time.Advance(TimeSpan.FromDays(3));

        var again = await AddAsync(service, "Same bytes");
        await cleanup.RunAsync();

        await Assert.That(await service.FindAsync(first.Id)).IsNull();
        await Assert.That(await service.FindAsync(again.Id)).IsNotNull();
        await Assert.That(File.Exists(Path.Combine(folder.Path, again.Hash))).IsTrue();
    }

    private static Task<Attachment> AddAsync(AttachmentService service, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return service.AddAsync(new MemoryStream(bytes), $"{text}.txt", "text/plain", bytes.Length);
    }

    /// <summary>A page whose content shows the attachment, as saving it records.</summary>
    private static async Task LinkAsync(TemporaryDatabase database, Guid attachmentId, bool pageDeleted)
    {
        var page = new LibraryPage { Title = "Garden", DeletedAt = pageDeleted ? database.Time.GetUtcNow() : null };
        await new PageStore(database).AddAsync(page);
        await using var context = database.CreateDbContext();
        context.Links.Add(new RecordLink
        {
            SourceKind = RecordKind.Page,
            SourceId = page.Id,
            TargetKind = RecordKind.Attachment,
            TargetId = attachmentId,
            Kind = LinkKind.Embed,
        });
        await context.SaveChangesAsync();
    }

    private static (AttachmentService Service, AttachmentFolder Folder) Create(TemporaryDatabase database)
    {
        var folder = AttachmentFolder.InDirectory(database.DataDirectory);
        return (new AttachmentService(new AttachmentStore(database, folder, database.Time)), folder);
    }

    private static async Task<TemporaryDatabase> MigratedDatabaseAsync()
    {
        var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        return database;
    }
}
