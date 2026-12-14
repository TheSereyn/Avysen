using Avysen.Core.Records;

namespace Avysen.Core.Pages;

/// <summary>
/// A page in the one shared library of pages. Called LibraryPage so it never clashes with the
/// <c>Page</c> component every screen is drawn in. Pages nest to any depth. The Areas a page is in are
/// held by <see cref="AreaPageEntry"/> rows, not by the page.
/// </summary>
public sealed class LibraryPage : Record
{
    public const int TitleMaxLength = 500;

    /// <summary>What a page with no title is called wherever its title is shown.</summary>
    public const string UntitledTitle = "Untitled";

    /// <summary>The page's title, which is empty until the user names it. Show <see cref="DisplayTitle"/> instead.</summary>
    public required string Title { get; set; }

    /// <summary>The title to show: <see cref="Title"/>, or Untitled if the page has none.</summary>
    public string DisplayTitle => Title.Length == 0 ? UntitledTitle : Title;

    /// <summary>The page this one sits under, or null for a top-level page.</summary>
    public Guid? ParentId { get; set; }

    /// <summary>The template the page started from. It is kept for the record: nothing changes it after the page's first content.</summary>
    public DocumentType DocumentType { get; set; }

    public PageWidth Width { get; set; }
}

/// <summary>The built-in templates a page starts from, named document types in the database. Stored as these numbers; never renumber them.</summary>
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
    public static string Of(PageWidth width) => width switch
    {
        PageWidth.Readable => "Readable",
        PageWidth.Wide => "Wide",
        PageWidth.Full => "Full width",
        _ => width.ToString(),
    };
}
