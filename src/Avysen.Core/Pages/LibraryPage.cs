using Avysen.Core.Records;

namespace Avysen.Core.Pages;

/// <summary>
/// A page in the one shared library of pages. Called LibraryPage so it never clashes with the
/// <c>Page</c> component every screen is drawn in. Pages nest to any depth.
/// </summary>
public sealed class LibraryPage : Record
{
    public const int TitleMaxLength = 500;

    public required string Title { get; set; }

    /// <summary>The page this one sits under, or null for a top-level page.</summary>
    public Guid? ParentId { get; set; }

    /// <summary>The Area the page is about, which lists it. It never owns the page.</summary>
    public Guid? AreaId { get; set; }

    public DocumentType DocumentType { get; set; }

    public PageWidth Width { get; set; }
}

/// <summary>The built-in document types. Stored as these numbers; never renumber them.</summary>
public enum DocumentType
{
    Note = 0,
    Reference = 1,
    Meeting = 2,
    Journal = 3,
    Decision = 4,
}

/// <summary>How wide a page's content is drawn. Stored as these numbers; never renumber them.</summary>
public enum PageWidth
{
    Readable = 0,
    Wide = 1,
    Full = 2,
}

public static class PageLabels
{
    public static string Of(DocumentType type) => type switch
    {
        DocumentType.Note => "Note",
        DocumentType.Reference => "Reference",
        DocumentType.Meeting => "Meeting",
        DocumentType.Journal => "Journal",
        DocumentType.Decision => "Decision",
        _ => type.ToString(),
    };

    public static string Of(PageWidth width) => width switch
    {
        PageWidth.Readable => "Readable",
        PageWidth.Wide => "Wide",
        PageWidth.Full => "Full width",
        _ => width.ToString(),
    };
}
