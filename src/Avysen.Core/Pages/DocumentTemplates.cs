namespace Avysen.Core.Pages;

/// <summary>A template a page can start from: what it is called, and what it is for.</summary>
public sealed record DocumentTemplate(DocumentType Type, string Name, string Purpose);

/// <summary>
/// The templates a page starts from: the content it opens with. A page records the template it started from, and
/// is free to change from there.
/// </summary>
public static class DocumentTemplates
{
    /// <summary>Every template, Note first, in the order they are offered.</summary>
    public static IReadOnlyList<DocumentTemplate> All { get; } =
    [
        new(DocumentType.Note, "Note", "A blank page."),
        new(DocumentType.Reference, "Reference", "Facts to look up: summary, details, sources."),
        new(DocumentType.Meeting, "Meeting", "Who came, what was said, decisions and actions."),
        new(DocumentType.Journal, "Journal", "A dated entry."),
        new(DocumentType.Decision, "Decision", "The question, the options, the choice and why."),
    ];

    /// <summary>The content a page starting from this template opens with, or null for an empty page.</summary>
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
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "There is no such template."),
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
