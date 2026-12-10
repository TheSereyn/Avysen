namespace Avysen.Core.Pages;

/// <summary>
/// The starter templates: the content a new page of each document type opens with. A type is otherwise only
/// a label, so changing a page's type never changes its content.
/// </summary>
public static class DocumentTemplates
{
    /// <summary>The content a new page of this type starts with, or null for an empty page.</summary>
    public static DocumentNode? For(DocumentType type) => type switch
    {
        DocumentType.Note => null,
        DocumentType.Reference => Document(
            Heading("Summary"), Paragraph(),
            Heading("Details"), Paragraph(),
            Heading("Sources"), BulletList()),
        DocumentType.Meeting => Document(
            Heading("Who's there"), BulletList(),
            Heading("Agenda"), OrderedList(),
            Heading("Notes"), Paragraph(),
            Heading("Actions"), Checklist()),
        DocumentType.Journal => Document(
            Heading("What happened"), Paragraph(),
            Heading("On my mind"), Paragraph(),
            Heading("Next"), Checklist()),
        DocumentType.Decision => Document(
            Heading("Context"), Paragraph(),
            Heading("Options"), BulletList(),
            Heading("Decision"), Paragraph(),
            Heading("Consequences"), Paragraph()),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "There is no such document type."),
    };

    private static DocumentNode Document(params DocumentNode[] blocks) => new() { Type = "doc", Content = [.. blocks] };

    private static DocumentNode Heading(string text) => new()
    {
        Type = "heading",
        Attrs = new() { ["level"] = System.Text.Json.JsonSerializer.SerializeToElement(2) },
        Content = [new DocumentNode { Type = "text", Text = text }],
    };

    private static DocumentNode Paragraph() => new() { Type = "paragraph" };

    private static DocumentNode Item(string type) => new() { Type = type, Content = [Paragraph()] };

    private static DocumentNode BulletList() => new() { Type = "bulletList", Content = [Item("listItem")] };

    private static DocumentNode OrderedList() => new() { Type = "orderedList", Content = [Item("listItem")] };

    private static DocumentNode Checklist() => new() { Type = "taskList", Content = [Item("taskItem")] };
}
