using System.Text;
using Avysen.Core.Pages;
using Avysen.Core.Records;
using Avysen.Data.Areas;
using Avysen.Data.Pages;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Tests.Pages;

public class PageContentStoreTests
{
    [Test]
    public async Task Saves_the_content_and_its_links_and_reads_them_back()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, store) = Services(database);
        var page = await pages.CreateAsync("Notes");
        var garden = await pages.CreateAsync("Garden");
        var content = await pages.GetContentAsync(page);

        await pages.SaveContentAsync(content, LinkingTo(garden.Id, "Read about the garden"));

        var stored = (await store.FindContentAsync(page.Id))!;
        await Assert.That(stored.Revision).IsEqualTo(1);
        await Assert.That(stored.Json).Contains("Read about the garden");
        await Assert.That(stored.CreatedAt).IsEqualTo(database.Time.GetUtcNow());
        var link = (await store.ListLinksFromAsync(RecordKind.Page, page.Id)).Single();
        await Assert.That((link.TargetKind, link.TargetId, link.Kind)).IsEqualTo((RecordKind.Page, garden.Id, LinkKind.Mention));
        await Assert.That(link.Id.Version).IsEqualTo(7);
    }

    [Test]
    public async Task Lists_when_each_pages_content_was_saved_and_a_recent_save_puts_it_first()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, store) = Services(database);
        var older = await pages.CreateAsync("Older");
        var typedIn = await pages.CreateAsync("Typed in");
        database.Time.Advance(TimeSpan.FromHours(1));
        await pages.CreateAsync("Newest");
        database.Time.Advance(TimeSpan.FromHours(1));
        await pages.SaveContentAsync(await pages.GetContentAsync(typedIn), LinkingTo(older.Id, "Some text"));

        var edited = await store.ListContentEditedAsync();

        await Assert.That(edited[typedIn.Id]).IsEqualTo(database.Time.GetUtcNow());
        await Assert.That((await pages.GetRecentAsync(10)).Select(page => page.Title)).IsEquivalentTo(["Typed in", "Newest", "Older"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Saving_again_replaces_the_links_and_leaves_other_pages_links_alone()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, store) = Services(database);
        var page = await pages.CreateAsync("Notes");
        var other = await pages.CreateAsync("Other");
        var garden = await pages.CreateAsync("Garden");
        var shed = await pages.CreateAsync("Shed");
        var content = await pages.GetContentAsync(page);
        await pages.SaveContentAsync(content, LinkingTo(garden.Id, "garden"));
        await pages.SaveContentAsync(await pages.GetContentAsync(other), LinkingTo(garden.Id, "garden"));

        await pages.SaveContentAsync(content, LinkingTo(shed.Id, "shed"));

        await Assert.That((await store.ListLinksFromAsync(RecordKind.Page, page.Id)).Select(link => link.TargetId)).IsEquivalentTo([shed.Id]);
        await Assert.That((await store.ListLinksFromAsync(RecordKind.Page, other.Id)).Select(link => link.TargetId)).IsEquivalentTo([garden.Id]);
    }

    [Test]
    public async Task A_save_that_fails_part_way_leaves_the_content_and_links_as_they_were()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, store) = Services(database);
        var page = await pages.CreateAsync("Notes");
        var other = await pages.CreateAsync("Other");
        var garden = await pages.CreateAsync("Garden");
        var content = await pages.GetContentAsync(page);
        await pages.SaveContentAsync(content, LinkingTo(garden.Id, "garden"));
        await pages.SaveContentAsync(await pages.GetContentAsync(other), LinkingTo(garden.Id, "garden"));
        var othersLink = (await store.ListLinksFromAsync(RecordKind.Page, other.Id)).Single();
        var before = (await store.FindContentAsync(page.Id))!.Json;

        // A new link whose ID another page's link already has fails on the last insert, after the
        // content has been updated and the page's old links deleted.
        content.Json = "changed";
        var clash = new RecordLink { Id = othersLink.Id, SourceKind = RecordKind.Page, SourceId = page.Id, TargetKind = RecordKind.Area, TargetId = garden.Id };

        await Assert.That(() => store.SaveContentAsync(content, [clash])).Throws<DbUpdateException>();

        await Assert.That((await store.FindContentAsync(page.Id))!.Json).IsEqualTo(before);
        await Assert.That((await store.ListLinksFromAsync(RecordKind.Page, page.Id)).Select(link => link.TargetId)).IsEquivalentTo([garden.Id]);
        await Assert.That(content.Revision).IsEqualTo(1);
    }

    [Test]
    public async Task A_save_that_meets_a_newer_version_saves_nothing()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, store) = Services(database);
        var page = await pages.CreateAsync("Notes");
        var garden = await pages.CreateAsync("Garden");
        var mine = await pages.GetContentAsync(page);
        var theirs = await pages.GetContentAsync(page);
        await pages.SaveContentAsync(theirs, LinkingTo(garden.Id, "theirs"));
        await pages.SaveContentAsync(theirs, LinkingTo(garden.Id, "theirs again"));
        mine = (await store.FindContentAsync(page.Id))!;
        mine.Revision = 1;

        await Assert.That(() => pages.SaveContentAsync(mine, LinkingTo(garden.Id, "mine"))).Throws<RecordConflictException>();

        await Assert.That((await store.FindContentAsync(page.Id))!.Json).Contains("theirs again");
    }

    [Test]
    public async Task Two_first_saves_of_one_page_conflict_rather_than_overwrite()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, store) = Services(database);
        var page = await pages.CreateAsync("Notes");
        var garden = await pages.CreateAsync("Garden");
        var mine = await pages.GetContentAsync(page);
        var theirs = await pages.GetContentAsync(page);
        await pages.SaveContentAsync(theirs, LinkingTo(garden.Id, "theirs"));

        await Assert.That(() => pages.SaveContentAsync(mine, LinkingTo(garden.Id, "mine"))).Throws<RecordConflictException>();

        await Assert.That((await store.FindContentAsync(page.Id))!.Json).Contains("theirs");
        await Assert.That(mine.Revision).IsEqualTo(0);
    }

    [Test]
    public async Task Lists_the_links_to_a_record_and_backlinks_follow_saves()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, store) = Services(database);
        var garden = await pages.CreateAsync("Garden");
        var plan = await pages.CreateAsync("Planting plan");
        var diary = await pages.CreateAsync("Diary");
        await pages.SaveContentAsync(await pages.GetContentAsync(plan), LinkingTo(garden.Id, "garden"));
        await pages.SaveContentAsync(await pages.GetContentAsync(diary), LinkingTo(plan.Id, "plan"));

        var links = await store.ListLinksToAsync(RecordKind.Page, garden.Id);

        await Assert.That(links.Select(link => link.SourceId)).IsEquivalentTo([plan.Id]);
        await Assert.That((await pages.GetBacklinksAsync(garden)).Select(page => page.Title)).IsEquivalentTo(["Planting plan"]);

        await pages.SaveContentAsync(await pages.GetContentAsync(plan), LinkingTo(diary.Id, "diary"));

        await Assert.That(await store.ListLinksToAsync(RecordKind.Page, garden.Id)).IsEmpty();
        await Assert.That((await pages.GetBacklinksAsync(diary)).Select(page => page.Title)).IsEquivalentTo(["Planting plan"]);
    }

    [Test]
    public async Task A_page_made_from_a_template_is_stored_with_its_content()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, store) = Services(database);

        var page = await pages.CreateAsync("Pick a boiler", type: DocumentType.Decision);

        await Assert.That((await store.FindAsync(page.Id))!.DocumentType).IsEqualTo(DocumentType.Decision);
        var stored = (await store.FindContentAsync(page.Id))!;
        await Assert.That(stored.Revision).IsEqualTo(1);
        await Assert.That(stored.Json).IsEqualTo(DocumentSchema.Write(DocumentTemplates.For(DocumentType.Decision)!));
    }

    [Test]
    public async Task An_empty_page_started_from_a_template_is_stored_with_its_content_and_template_together()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, store) = Services(database);
        var page = await pages.CreateAsync("");

        await pages.StartFromTemplateAsync(page, DocumentType.Meeting);

        var stored = (await store.FindAsync(page.Id))!;
        await Assert.That((stored.DocumentType, stored.Revision)).IsEqualTo((DocumentType.Meeting, 2));
        var content = (await store.FindContentAsync(page.Id))!;
        await Assert.That((content.Revision, content.Json)).IsEqualTo((1, DocumentSchema.Write(DocumentTemplates.For(DocumentType.Meeting)!)));
    }

    [Test]
    public async Task Starting_from_a_template_saves_neither_the_page_nor_the_content_when_the_page_was_changed_since()
    {
        using var database = await MigratedDatabaseAsync();
        var (pages, store) = Services(database);
        var page = await pages.CreateAsync("");
        await pages.RenameAsync((await store.FindAsync(page.Id))!, "Renamed elsewhere");

        await Assert.That(() => pages.StartFromTemplateAsync(page, DocumentType.Journal)).Throws<RecordConflictException>();

        await Assert.That((await store.FindAsync(page.Id))!.DocumentType).IsEqualTo(DocumentType.Note);
        await Assert.That(await store.FindContentAsync(page.Id)).IsNull();
    }

    [Test]
    public async Task A_page_is_not_stored_if_its_content_cannot_be()
    {
        using var database = await MigratedDatabaseAsync();
        var (_, store) = Services(database);

        // The database refuses content without JSON, after the page has been inserted in the same transaction.
        await Assert.That(() => store.AddAsync(new LibraryPage { Title = "Half made" }, new PageContent { Json = null!, SchemaVersion = 1 }))
            .Throws<DbUpdateException>();

        await Assert.That(await store.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Content_needs_its_page()
    {
        using var database = await MigratedDatabaseAsync();
        var (_, store) = Services(database);

        await Assert.That(() => store.SaveContentAsync(new PageContent { Id = Guid.CreateVersion7(), Json = "{}", SchemaVersion = 1 }, []))
            .Throws<DbUpdateException>();
    }

    private static (PageService Pages, PageStore Store) Services(TemporaryDatabase database)
    {
        var store = new PageStore(database);
        return (new PageService(store, new AreaStore(database), database.Time), store);
    }

    private static ReadOnlyMemory<byte> LinkingTo(Guid pageId, string text) => Encoding.UTF8.GetBytes(
        $$$"""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"{{{text}}} "},{"type":"recordLink","attrs":{"kind":"page","id":"{{{pageId}}}"}}]}]}""");

    private static async Task<TemporaryDatabase> MigratedDatabaseAsync()
    {
        var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        return database;
    }
}
