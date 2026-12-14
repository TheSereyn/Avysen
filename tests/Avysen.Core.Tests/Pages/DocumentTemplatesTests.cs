using Avysen.Core.Pages;

namespace Avysen.Core.Tests.Pages;

public class DocumentTemplatesTests
{
    public static IEnumerable<DocumentType> Types() => Enum.GetValues<DocumentType>();

    [Test]
    [MethodDataSource(nameof(Types))]
    public async Task Every_starter_template_passes_the_schema_check_unchanged(DocumentType type)
    {
        var template = DocumentTemplates.For(type) ?? DocumentSchema.Empty();
        var json = DocumentSchema.Write(template);

        var read = DocumentSchema.Read(json);

        await Assert.That(DocumentSchema.Write(read)).IsEqualTo(json);
    }

    [Test]
    public async Task A_note_starts_empty_and_every_other_type_has_a_template()
    {
        await Assert.That(DocumentTemplates.For(DocumentType.Note)).IsNull();
        foreach (var type in Types().Where(type => type != DocumentType.Note))
        {
            await Assert.That(DocumentTemplates.For(type)).IsNotNull();
        }
    }

    [Test]
    public async Task A_template_holds_no_links()
    {
        foreach (var template in Types().Select(DocumentTemplates.For).OfType<DocumentNode>())
        {
            await Assert.That(DocumentSchema.LinksOf(template)).IsEmpty();
        }
    }

    [Test]
    public async Task Every_type_is_offered_once_with_a_name_and_a_line_saying_what_it_is_for_and_a_note_comes_first()
    {
        await Assert.That(DocumentTemplates.All.Select(template => template.Type)).IsEquivalentTo(Types());
        await Assert.That(DocumentTemplates.All[0].Type).IsEqualTo(DocumentType.Note);
        await Assert.That(DocumentTemplates.All.Select(template => template.Name)).IsEquivalentTo(["Note", "Reference", "Meeting", "Journal", "Decision"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        foreach (var template in DocumentTemplates.All)
        {
            await Assert.That(template.Purpose).IsNotEmpty();
        }
    }

    [Test]
    public async Task Only_a_note_is_empty()
    {
        foreach (var template in DocumentTemplates.All)
        {
            await Assert.That(DocumentSchema.IsEmpty(DocumentTemplates.For(template.Type) ?? DocumentSchema.Empty())).IsEqualTo(template.Type == DocumentType.Note);
        }
    }

    [Test]
    public async Task A_document_is_empty_when_it_holds_only_empty_paragraphs()
    {
        await Assert.That(DocumentSchema.IsEmpty(new DocumentNode { Type = "doc" })).IsTrue();
        await Assert.That(DocumentSchema.IsEmpty(DocumentSchema.Empty())).IsTrue();
        await Assert.That(DocumentSchema.IsEmpty(new DocumentNode { Type = "doc", Content = [new() { Type = "paragraph" }, new() { Type = "paragraph" }] })).IsTrue();
        await Assert.That(DocumentSchema.IsEmpty(new DocumentNode { Type = "doc", Content = [DocumentSchema.Paragraph("Hello")] })).IsFalse();
        await Assert.That(DocumentSchema.IsEmpty(new DocumentNode { Type = "doc", Content = [new() { Type = "divider" }] })).IsFalse();
    }
}
