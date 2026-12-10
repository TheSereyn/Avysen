using System.Text;
using Avysen.Core.Pages;
using Avysen.Core.Records;
using Avysen.Core.Tests.Areas;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace Avysen.Core.Tests.Pages;

public class PageContentTests
{
    private readonly MemoryPageStore _store = new();
    private readonly PageService _pages;

    public PageContentTests() => _pages = new PageService(_store, new MemoryAreaStore(), new FakeTimeProvider());

    [Test]
    public async Task A_page_never_saved_has_an_empty_document()
    {
        var page = await _pages.CreateAsync("Notes");

        var content = await _pages.GetContentAsync(page);

        await Assert.That(content.Id).IsEqualTo(page.Id);
        await Assert.That(content.Revision).IsEqualTo(0);
        await Assert.That(content.Json).IsEqualTo("""{"type":"doc","content":[{"type":"paragraph"}]}""");
        await Assert.That(PageService.ReadContent(content).Type).IsEqualTo("doc");
    }

    [Test]
    public async Task Saving_stores_the_document_and_records_its_links()
    {
        var page = await _pages.CreateAsync("Notes");
        var other = await _pages.CreateAsync("Garden");
        var task = Guid.CreateVersion7();
        var content = await _pages.GetContentAsync(page);

        await _pages.SaveContentAsync(content, Json($$$"""
            {"type":"doc","content":[
              {"type":"paragraph","content":[{"type":"text","marks":[{"type":"link","attrs":{"href":"avysen:page/{{{other.Id}}}","title":null}}],"text":"Garden"}]},
              {"type":"taskRef","attrs":{"taskId":"{{{task}}}"}}]}
            """));

        var stored = await _pages.GetContentAsync(page);
        await Assert.That(stored.Revision).IsEqualTo(1);
        await Assert.That(stored.SchemaVersion).IsEqualTo(DocumentSchema.Version);
        await Assert.That(stored.Json).Contains("Garden");
        var links = await _pages.GetLinksFromAsync(page);
        await Assert.That(links.Select(link => (link.TargetKind, link.TargetId, link.Kind)))
            .IsEquivalentTo([(RecordKind.Page, other.Id, LinkKind.Mention), (RecordKind.Task, task, LinkKind.Embed)], CollectionOrdering.Any);
    }

    [Test]
    public async Task Saving_again_replaces_the_links()
    {
        var page = await _pages.CreateAsync("Notes");
        var task = Guid.CreateVersion7();
        var content = await _pages.GetContentAsync(page);
        await _pages.SaveContentAsync(content, Json($$$"""{"type":"doc","content":[{"type":"taskRef","attrs":{"taskId":"{{{task}}}"}}]}"""));

        await _pages.SaveContentAsync(content, Json("""{"type":"doc","content":[{"type":"paragraph"}]}"""));

        await Assert.That(await _pages.GetLinksFromAsync(page)).IsEmpty();
        await Assert.That((await _pages.GetContentAsync(page)).Revision).IsEqualTo(2);
    }

    [Test]
    public async Task An_invalid_document_is_refused_and_nothing_changes()
    {
        var page = await _pages.CreateAsync("Notes");
        var content = await _pages.GetContentAsync(page);

        await Assert.That(() => _pages.SaveContentAsync(content, Json("""{"type":"doc","content":[{"type":"script"}]}""")))
            .Throws<InvalidDocumentException>();

        await Assert.That((await _pages.GetContentAsync(page)).Revision).IsEqualTo(0);
        await Assert.That(content.Json).IsEqualTo("""{"type":"doc","content":[{"type":"paragraph"}]}""");
    }

    [Test]
    public async Task A_save_that_meets_a_newer_version_is_refused_and_never_overwrites()
    {
        var page = await _pages.CreateAsync("Notes");
        var content = await _pages.GetContentAsync(page);
        var elsewhere = """{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"From another window"}]}]}""";
        _store.ChangeContentElsewhere(page.Id, elsewhere);

        await Assert.That(() => _pages.SaveContentAsync(content, Json("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"Mine"}]}]}""")))
            .Throws<RecordConflictException>();

        await Assert.That((await _pages.GetContentAsync(page)).Json).IsEqualTo(elsewhere);
        await Assert.That(content.Json).IsEqualTo("""{"type":"doc","content":[{"type":"paragraph"}]}""");
    }

    [Test]
    public async Task Content_from_a_newer_version_of_avysen_is_not_opened()
    {
        var content = new PageContent { Id = Guid.CreateVersion7(), SchemaVersion = DocumentSchema.Version + 1, Json = """{"type":"doc","content":[{"type":"paragraph"}]}""" };

        await Assert.That(() => PageService.ReadContent(content)).Throws<InvalidDocumentException>();
    }

    [Test]
    public async Task Stored_content_is_read_strictly()
    {
        var content = new PageContent { Id = Guid.CreateVersion7(), SchemaVersion = DocumentSchema.Version, Json = """{"type":"doc","type":"doc","content":[{"type":"paragraph"}]}""" };

        await Assert.That(() => PageService.ReadContent(content)).Throws<InvalidDocumentException>();
    }

    private static ReadOnlyMemory<byte> Json(string json) => Encoding.UTF8.GetBytes(json);
}
