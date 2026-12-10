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
}
