using System.Text;
using System.Text.Json.Nodes;
using Avysen.Core.Pages;
using TUnit.Assertions.Enums;

namespace Avysen.Core.Tests.Pages;

public class DocumentSchemaTests
{
    private static readonly string _everyNode = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Pages", "every-node.json"));

    [Test]
    public async Task The_schema_is_the_one_the_editor_island_has()
    {
        var expected = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Pages", "schema.json")));

        // editor/schema.json is also checked against the island's schema by its own test (npm test).
        await Assert.That(JsonNode.DeepEquals(DocumentSchema.Describe(), expected)).IsTrue()
            .Because($"the schema described here is {DocumentSchema.Describe().ToJsonString()}");
    }

    [Test]
    public async Task Reads_a_document_with_every_node_and_mark_the_editor_writes()
    {
        var document = DocumentSchema.Read(_everyNode);

        await Assert.That(document.Content!.Count).IsEqualTo(15);
        await Assert.That(JsonNode.DeepEquals(JsonNode.Parse(DocumentSchema.Write(document)), JsonNode.Parse(_everyNode))).IsTrue();
    }

    [Test]
    public async Task Writing_keeps_text_readable_and_reads_back_the_same()
    {
        var json = """{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"Café \"quoted\" <b> & ✓"}]}]}""";

        var written = DocumentSchema.Write(DocumentSchema.Read(json));

        await Assert.That(written).IsEqualTo(json);
    }

    [Test]
    public async Task Finds_the_pages_and_areas_it_links_to_and_the_tasks_and_files_it_embeds_each_once()
    {
        var page = Guid.CreateVersion7();
        var area = Guid.CreateVersion7();
        var task = Guid.CreateVersion7();
        var image = Guid.CreateVersion7();
        var file = Guid.CreateVersion7();
        var json = $$$"""
            {"type":"doc","content":[
              {"type":"paragraph","content":[
                {"type":"recordLink","attrs":{"kind":"page","id":"{{{page}}}"}},
                {"type":"text","text":" "},
                {"type":"recordLink","attrs":{"kind":"page","id":"{{{page}}}"},"marks":[{"type":"bold"}]},
                {"type":"recordLink","attrs":{"kind":"area","id":"{{{area}}}"}},
                {"type":"text","marks":[{"type":"link","attrs":{"href":"https://example.com/","title":null}}],"text":"web"}]},
              {"type":"taskRef","attrs":{"taskId":"{{{task}}}"}},
              {"type":"blockquote","content":[{"type":"taskRef","attrs":{"taskId":"{{{task}}}"}}]},
              {"type":"image","attrs":{"id":"{{{image}}}","alt":"Garden"}},
              {"type":"callout","content":[{"type":"attachment","attrs":{"id":"{{{file}}}","name":"Manual.pdf"}},{"type":"image","attrs":{"id":"{{{image}}}"}}]}]}
            """;

        var links = DocumentSchema.LinksOf(DocumentSchema.Read(json));

        await Assert.That(links).IsEquivalentTo(
            [(RecordKind.Page, page, LinkKind.Mention), (RecordKind.Area, area, LinkKind.Mention), (RecordKind.Task, task, LinkKind.Embed),
                (RecordKind.Attachment, image, LinkKind.Embed), (RecordKind.Attachment, file, LinkKind.Embed)],
            CollectionOrdering.Any);
    }

    [Test]
    // Not JSON in the editor's form.
    [Arguments("""{"type":"doc","type":"doc","content":[{"type":"paragraph"}]}""", "duplicate property")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","attrs":{"x":1,"x":2}}]}""", "duplicate attribute")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph"}],"extra":1}""", "unknown property")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph"},]}""", "trailing comma")]
    [Arguments("""{"type":"doc",/* note */"content":[{"type":"paragraph"}]}""", "comment")]
    [Arguments("""{"content":[{"type":"paragraph"}]}""", "missing type")]
    [Arguments("""{"type":null,"content":[{"type":"paragraph"}]}""", "null type")]
    [Arguments("""[]""", "not an object")]
    [Arguments("""null""", "null")]
    // Not the schema.
    [Arguments("""{"type":"paragraph"}""", "not a doc")]
    [Arguments("""{"type":"doc"}""", "empty doc")]
    [Arguments("""{"type":"doc","content":[{"type":"script"}]}""", "unknown node")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","attrs":{"style":"x"}}]}""", "unknown attribute")]
    [Arguments("""{"type":"doc","content":[{"type":"heading","attrs":{"level":4}}]}""", "heading level 4")]
    [Arguments("""{"type":"doc","content":[{"type":"heading","attrs":{"level":"1"}}]}""", "heading level as text")]
    [Arguments("""{"type":"doc","content":[{"type":"text","text":"loose"}]}""", "text in a doc")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":""}]}]}""", "empty text")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","text":"x"}]}""", "text on a paragraph")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","marks":[{"type":"bold"}]}]}""", "mark on a block")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"x","marks":[{"type":"underline"}]}]}]}""", "unknown mark")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"x","marks":[{"type":"bold"},{"type":"bold"}]}]}]}""", "mark twice")]
    [Arguments("""{"type":"doc","content":[{"type":"codeBlock","attrs":{"language":null},"content":[{"type":"text","text":"x","marks":[{"type":"bold"}]}]}]}""", "mark in code")]
    [Arguments("""{"type":"doc","content":[{"type":"codeBlock","attrs":{"language":"a b"}}]}""", "language with a space")]
    [Arguments("""{"type":"doc","content":[{"type":"bulletList","content":[{"type":"paragraph"}]}]}""", "paragraph in a list")]
    [Arguments("""{"type":"doc","content":[{"type":"bulletList"}]}""", "empty list")]
    [Arguments("""{"type":"doc","content":[{"type":"bulletList","content":[{"type":"listItem","content":[{"type":"heading","attrs":{"level":1}}]}]}]}""", "item not starting with a paragraph")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"recordLink","attrs":{"kind":"task","id":"0193a1b2-0000-7000-8000-000000000002"}}]}]}""", "link to a task")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"recordLink","attrs":{"kind":"page","id":"0193A1B2-0000-7000-8000-000000000002"}}]}]}""", "link id in capitals")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"recordLink","attrs":{"kind":"page","id":"{0193a1b2-0000-7000-8000-000000000002}"}}]}]}""", "link id in braces")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"recordLink","attrs":{"kind":"page"}}]}]}""", "link without an id")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"recordLink","attrs":{"id":"0193a1b2-0000-7000-8000-000000000002"}}]}]}""", "link without a kind")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"recordLink","attrs":{"kind":"page","id":"0193a1b2-0000-7000-8000-000000000002"},"content":[{"type":"text","text":"x"}]}]}]}""", "text in a link")]
    [Arguments("""{"type":"doc","content":[{"type":"recordLink","attrs":{"kind":"page","id":"0193a1b2-0000-7000-8000-000000000002"}}]}""", "link outside a paragraph")]
    [Arguments("""{"type":"doc","content":[{"type":"taskRef"}]}""", "embed without a task")]
    [Arguments("""{"type":"doc","content":[{"type":"image"}]}""", "image without a file")]
    [Arguments("""{"type":"doc","content":[{"type":"image","attrs":{"id":"../../avysen.db"}}]}""", "image with a path")]
    [Arguments("""{"type":"doc","content":[{"type":"image","attrs":{"id":"0193A1B2-0000-7000-8000-000000000004"}}]}""", "image id in capitals")]
    [Arguments("""{"type":"doc","content":[{"type":"image","attrs":{"id":"0193a1b2-0000-7000-8000-000000000004","src":"https://example.com/a.png"}}]}""", "image with an address")]
    [Arguments("""{"type":"doc","content":[{"type":"image","attrs":{"id":"0193a1b2-0000-7000-8000-000000000004","src":"data:image/png;base64,AAAA"}}]}""", "image with a data address")]
    [Arguments("""{"type":"doc","content":[{"type":"image","attrs":{"id":"0193a1b2-0000-7000-8000-000000000004","onerror":"alert(1)"}}]}""", "image with an event attribute")]
    [Arguments("""{"type":"doc","content":[{"type":"iframe","attrs":{"src":"https://example.com/"}}]}""", "frame")]
    [Arguments("""{"type":"doc","content":[{"type":"image","attrs":{"id":"0193a1b2-0000-7000-8000-000000000004","alt":null}}]}""", "image text not text")]
    [Arguments("""{"type":"doc","content":[{"type":"attachment","attrs":{"id":"0193a1b2-0000-7000-8000-000000000005"}}]}""", "file without a name")]
    [Arguments("""{"type":"doc","content":[{"type":"attachment","attrs":{"id":"0193a1b2-0000-7000-8000-000000000005","name":""}}]}""", "file with an empty name")]
    [Arguments("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"image","attrs":{"id":"0193a1b2-0000-7000-8000-000000000004"}}]}]}""", "image inside text")]
    [Arguments("""{"type":"doc","content":[{"type":"taskQuery","attrs":{"area":"elsewhere"}}]}""", "task list in an unknown area")]
    [Arguments("""{"type":"doc","content":[{"type":"taskQuery","attrs":{"area":"0193A1B2-0000-7000-8000-000000000002"}}]}""", "task list area in capitals")]
    [Arguments("""{"type":"doc","content":[{"type":"taskQuery","attrs":{"subAreas":"yes"}}]}""", "task list sub-areas as text")]
    [Arguments("""{"type":"doc","content":[{"type":"taskQuery","attrs":{"status":"sleeping"}}]}""", "task list status unknown")]
    [Arguments("""{"type":"doc","content":[{"type":"taskQuery","attrs":{"due":"someday"}}]}""", "task list due unknown")]
    [Arguments("""{"type":"doc","content":[{"type":"taskQuery","attrs":{"priority":"urgent"}}]}""", "task list priority unknown")]
    [Arguments("""{"type":"doc","content":[{"type":"taskQuery","attrs":{"tasks":[]}}]}""", "task list holding tasks")]
    [Arguments("""{"type":"doc","content":[{"type":"taskQuery","content":[{"type":"paragraph"}]}]}""", "content in a task list")]
    [Arguments("""{"type":"doc","content":[{"type":"taskRef","attrs":{"taskId":"not-a-guid"}}]}""", "embed with a bad task")]
    [Arguments("""{"type":"doc","content":[{"type":"taskRef","attrs":{"taskId":"0193a1b2-0000-7000-8000-000000000002"},"content":[{"type":"paragraph"}]}]}""", "content in an embed")]
    [Arguments("""{"type":"doc","content":[{"type":"table","content":[{"type":"tableRow","content":[{"type":"tableCell","attrs":{"colspan":0,"rowspan":1,"colwidth":null,"align":null},"content":[{"type":"paragraph"}]}]}]}]}""", "no columns")]
    [Arguments("""{"type":"doc","content":[{"type":"table","content":[{"type":"tableRow","content":[{"type":"tableCell","attrs":{"colspan":1,"rowspan":1,"colwidth":null,"align":"justify"},"content":[{"type":"paragraph"}]}]}]}]}""", "unknown alignment")]
    [Arguments("""{"type":"doc","content":[{"type":"table","content":[{"type":"tableRow","content":[{"type":"tableCell","attrs":{"colspan":1,"rowspan":1,"colwidth":[null],"align":null},"content":[{"type":"paragraph"}]}]}]}]}""", "column width not a number")]
    [Arguments("""{"type":"doc","content":[{"type":"table","content":[{"type":"tableRow","content":[{"type":"tableCell","attrs":{"colspan":2},"content":[{"type":"paragraph"}]}]}]}]}""", "merged columns")]
    [Arguments("""{"type":"doc","content":[{"type":"table","content":[{"type":"tableRow","content":[{"type":"tableCell","attrs":{"rowspan":2},"content":[{"type":"paragraph"}]}]},{"type":"tableRow","content":[{"type":"tableCell","content":[{"type":"paragraph"}]}]}]}]}""", "merged rows")]
    [Arguments("""{"type":"doc","content":[{"type":"table","content":[{"type":"tableRow","content":[{"type":"tableCell","content":[{"type":"paragraph"}]},{"type":"tableCell","content":[{"type":"paragraph"}]}]},{"type":"tableRow","content":[{"type":"tableCell","content":[{"type":"paragraph"}]}]}]}]}""", "rows of different lengths")]
    [Arguments("""{"type":"doc","content":[{"type":"table","content":[{"type":"tableRow"}]}]}""", "row without cells")]
    public async Task Refuses_a_document_that_breaks_a_rule(string json, string rule)
    {
        await Assert.That(() => DocumentSchema.Read(json)).Throws<InvalidDocumentException>().Because(rule);
    }

    [Test]
    [Arguments("javascript:alert(1)")]
    [Arguments(" javascript:alert(1)")]
    [Arguments("JAVASCRIPT:alert(1)")]
    [Arguments("vbscript:msgbox(1)")]
    [Arguments("mailto:someone@example.com")]
    [Arguments("data:text/html,x")]
    [Arguments("file:///etc/passwd")]
    [Arguments("ftp://example.com/")]
    [Arguments("https:example.com")]
    [Arguments("/pages/x")]
    [Arguments("avysen:page/0193a1b2-0000-7000-8000-000000000002")]
    [Arguments("avysen:area/0193a1b2-0000-7000-8000-000000000002")]
    [Arguments("")]
    public async Task Refuses_a_web_link_to_anything_but_the_web(string href)
    {
        await Assert.That(() => DocumentSchema.Read(WithLink($"\"{href}\""))).Throws<InvalidDocumentException>();
    }

    [Test]
    public async Task Refuses_a_link_without_an_address()
    {
        await Assert.That(() => DocumentSchema.Read(WithLink("null"))).Throws<InvalidDocumentException>();
        await Assert.That(() => DocumentSchema.Read("""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"x","marks":[{"type":"link"}]}]}]}"""))
            .Throws<InvalidDocumentException>();
    }

    [Test]
    [Arguments("https://example.com/a?b=c#d")]
    [Arguments("HTTP://EXAMPLE.COM/")]
    public async Task Accepts_a_link_to_the_web(string href)
    {
        await Assert.That(() => DocumentSchema.Read(WithLink($"\"{href}\""))).ThrowsNothing();
    }

    [Test]
    public async Task Accepts_every_address_the_editor_keeps()
    {
        // The island's own test (npm test) checks that it keeps, mends or drops each of these.
        var addresses = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Pages", "addresses.json")))!;
        var kept = addresses["kept"]!.AsArray().Concat(addresses["mended"]!.AsObject().Select(mended => mended.Value)).ToList();

        await Assert.That(kept.Count).IsGreaterThan(10);
        foreach (var address in kept)
        {
            await Assert.That(() => DocumentSchema.Read(WithLink(address!.ToJsonString()))).ThrowsNothing().Because(address!.ToJsonString());
        }
    }

    [Test]
    public async Task Refuses_a_document_nested_deeper_than_the_limit()
    {
        await Assert.That(() => DocumentSchema.Read(Nested(DocumentSchema.MaxDepth))).ThrowsNothing();
        await Assert.That(() => DocumentSchema.Read(Nested(DocumentSchema.MaxDepth + 1))).Throws<InvalidDocumentException>();
        // Far deeper than the parser itself allows, which must still be refused cleanly.
        await Assert.That(() => DocumentSchema.Read(Nested(1000))).Throws<InvalidDocumentException>();
    }

    [Test]
    public async Task Refuses_a_document_larger_than_the_limit()
    {
        var text = new string('a', DocumentSchema.MaxBytes);
        var json = $$"""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"{{text}}"}]}]}""";

        await Assert.That(() => DocumentSchema.Read(Encoding.UTF8.GetBytes(json))).Throws<InvalidDocumentException>();
    }

    [Test]
    public async Task Says_what_rule_a_document_breaks_without_repeating_its_text()
    {
        var json = """{"type":"doc","content":[{"type":"secret-node-name","content":[{"type":"text","text":"secret text"}]}]}""";

        var exception = await Assert.That(() => DocumentSchema.Read(json)).Throws<InvalidDocumentException>();

        await Assert.That(exception!.Message).DoesNotContain("secret");
    }

    [Test]
    public async Task The_empty_document_is_one_the_schema_allows()
    {
        await Assert.That(DocumentSchema.Write(DocumentSchema.Read(DocumentSchema.Write(DocumentSchema.Empty()))))
            .IsEqualTo("""{"type":"doc","content":[{"type":"paragraph"}]}""");
    }

    [Test]
    public async Task Writes_a_document_as_deep_as_the_limit()
    {
        var json = Nested(DocumentSchema.MaxDepth);

        await Assert.That(DocumentSchema.Write(DocumentSchema.Read(json))).IsEqualTo(json);
    }

    private static string WithLink(string href) =>
        $$$"""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"x","marks":[{"type":"link","attrs":{"href":{{{href}}},"title":null}}]}]}]}""";

    /// <summary>A document whose nodes nest <paramref name="depth"/> deep: the doc, quotes, and a paragraph at the bottom.</summary>
    private static string Nested(int depth)
    {
        var json = """{"type":"paragraph"}""";
        for (var level = 2; level < depth; level++)
        {
            json = $$"""{"type":"blockquote","content":[{{json}}]}""";
        }

        return $$"""{"type":"doc","content":[{{json}}]}""";
    }
}
