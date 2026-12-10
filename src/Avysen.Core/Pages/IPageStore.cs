namespace Avysen.Core.Pages;

/// <summary>Stores pages.</summary>
public interface IPageStore
{
    /// <summary>Every page that is neither archived nor deleted.</summary>
    Task<IReadOnlyList<LibraryPage>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>The page with this ID, even if it is archived or deleted.</summary>
    Task<LibraryPage?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(LibraryPage page, CancellationToken cancellationToken = default);

    /// <summary>Saves changes to existing pages in one transaction.</summary>
    /// <exception cref="Records.RecordConflictException">One of them was changed since it was read; nothing was saved.</exception>
    Task UpdateAsync(IReadOnlyCollection<LibraryPage> pages, CancellationToken cancellationToken = default);
}
