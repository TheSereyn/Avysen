namespace Avysen.Core.Pages;

/// <summary>Stores pages.</summary>
public interface IPageStore
{
    /// <summary>Every page that is neither archived nor deleted.</summary>
    Task<IReadOnlyList<LibraryPage>> ListAsync(CancellationToken cancellationToken = default);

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

    /// <summary>The links to a record.</summary>
    Task<IReadOnlyList<RecordLink>> ListLinksToAsync(RecordKind kind, Guid id, CancellationToken cancellationToken = default);

    /// <summary>The links from a record.</summary>
    Task<IReadOnlyList<RecordLink>> ListLinksFromAsync(RecordKind kind, Guid id, CancellationToken cancellationToken = default);
}
