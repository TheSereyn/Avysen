namespace Avysen.Core.Pages;

/// <summary>Stores pages.</summary>
public interface IPageStore
{
    /// <summary>Every page that is neither archived nor deleted.</summary>
    Task<IReadOnlyList<LibraryPage>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Every page, archived and deleted ones too.</summary>
    Task<IReadOnlyList<LibraryPage>> ListAllAsync(CancellationToken cancellationToken = default);

    /// <summary>The page with this ID, even if it is archived or deleted.</summary>
    Task<LibraryPage?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Adds a page, with its first content if it has any, in one transaction. The content takes the page's new ID.</summary>
    Task AddAsync(LibraryPage page, PageContent? content = null, CancellationToken cancellationToken = default);

    /// <summary>Saves changes to existing pages in one transaction.</summary>
    /// <exception cref="Records.RecordConflictException">One of them was changed since it was read; nothing was saved.</exception>
    Task UpdateAsync(IReadOnlyCollection<LibraryPage> pages, CancellationToken cancellationToken = default);

    /// <summary>A page's content, or null if it has never been saved.</summary>
    Task<PageContent?> FindContentAsync(Guid pageId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a page's content, adding it if its revision is 0, and replaces the links found in it with
    /// <paramref name="links"/>, in one transaction.
    /// </summary>
    /// <exception cref="Records.RecordConflictException">The content was saved by someone else since it was read; nothing was saved.</exception>
    Task SaveContentAsync(PageContent content, IReadOnlyCollection<RecordLink> links, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a page and its content together, adding the content if its revision is 0, in one transaction: a page starting
    /// from a template. The links found in the content are cleared, as a template holds none.
    /// </summary>
    /// <exception cref="Records.RecordConflictException">The page or the content was changed since it was read; nothing was saved.</exception>
    Task StartFromTemplateAsync(LibraryPage page, PageContent content, CancellationToken cancellationToken = default);

    /// <summary>When each page's content was last saved, by page ID. A page whose content has never been saved isn't in it.</summary>
    Task<IReadOnlyDictionary<Guid, DateTimeOffset>> ListContentEditedAsync(CancellationToken cancellationToken = default);

    /// <summary>The links to a record.</summary>
    Task<IReadOnlyList<RecordLink>> ListLinksToAsync(RecordKind kind, Guid id, CancellationToken cancellationToken = default);

    /// <summary>The links from a record.</summary>
    Task<IReadOnlyList<RecordLink>> ListLinksFromAsync(RecordKind kind, Guid id, CancellationToken cancellationToken = default);

    /// <summary>An Area's entries: the pages added to it and those hidden in it.</summary>
    Task<IReadOnlyList<AreaPageEntry>> ListAreaEntriesAsync(Guid areaId, CancellationToken cancellationToken = default);

    /// <summary>The entries on these pages, in every Area.</summary>
    Task<IReadOnlyList<AreaPageEntry>> ListAreaEntriesForPagesAsync(IReadOnlyCollection<Guid> pageIds, CancellationToken cancellationToken = default);

    /// <summary>Adds, changes and removes Area entries in one transaction.</summary>
    /// <exception cref="Records.RecordConflictException">
    /// An entry changed or removed was changed since it was read, or a page added already has an entry in the Area; nothing was saved.
    /// </exception>
    Task SaveAreaEntriesAsync(
        IReadOnlyCollection<AreaPageEntry> added,
        IReadOnlyCollection<AreaPageEntry> changed,
        IReadOnlyCollection<AreaPageEntry> removed,
        CancellationToken cancellationToken = default);
}
