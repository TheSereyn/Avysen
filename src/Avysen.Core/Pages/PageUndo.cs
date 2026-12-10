namespace Avysen.Core.Pages;

/// <summary>
/// What archiving or deleting a page changed, so <see cref="PageService.UndoAsync"/> can put back
/// exactly those pages. Each copy carries the revision it was saved with, so a change made since
/// conflicts rather than being overwritten.
/// </summary>
public sealed record PageUndo(PageUndo.Action Kind, IReadOnlyList<LibraryPage> Pages)
{
    public enum Action
    {
        Archive,
        Delete,
    }

    internal static PageUndo Of(Action kind, IEnumerable<LibraryPage> pages) => new(kind, pages.Select(Copy).ToList());

    internal static LibraryPage Copy(LibraryPage page) => new()
    {
        Id = page.Id,
        Title = page.Title,
        ParentId = page.ParentId,
        AreaId = page.AreaId,
        DocumentType = page.DocumentType,
        Width = page.Width,
        CreatedAt = page.CreatedAt,
        UpdatedAt = page.UpdatedAt,
        Revision = page.Revision,
        IsArchived = page.IsArchived,
        DeletedAt = page.DeletedAt,
    };
}
