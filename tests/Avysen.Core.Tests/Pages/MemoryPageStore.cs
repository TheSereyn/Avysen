using Avysen.Core.Pages;
using Avysen.Core.Records;

namespace Avysen.Core.Tests.Pages;

/// <summary>A page store in memory that hands out copies and checks revisions like the real one.</summary>
internal sealed class MemoryPageStore : IPageStore
{
    private readonly Dictionary<Guid, LibraryPage> _pages = [];

    public IEnumerable<LibraryPage> All => _pages.Values.Select(Copy);

    public Task<IReadOnlyList<LibraryPage>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<LibraryPage>>(_pages.Values.Where(page => !page.IsArchived && page.DeletedAt is null).Select(Copy).ToList());

    public Task<LibraryPage?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_pages.TryGetValue(id, out var page) ? Copy(page) : null);

    public Task AddAsync(LibraryPage page, CancellationToken cancellationToken = default)
    {
        page.Id = Guid.CreateVersion7();
        page.Revision = 1;
        _pages[page.Id] = Copy(page);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(IReadOnlyCollection<LibraryPage> pages, CancellationToken cancellationToken = default)
    {
        if (pages.FirstOrDefault(page => !_pages.TryGetValue(page.Id, out var stored) || stored.Revision != page.Revision) is { } stale)
        {
            throw new RecordConflictException(nameof(LibraryPage), stale.Id);
        }

        foreach (var page in pages)
        {
            page.Revision++;
            _pages[page.Id] = Copy(page);
        }

        return Task.CompletedTask;
    }

    /// <summary>Changes a stored page behind the caller's back, as another window would.</summary>
    public void ChangeElsewhere(Guid id) => _pages[id].Revision++;

    private static LibraryPage Copy(LibraryPage page) => new()
    {
        Id = page.Id,
        Title = page.Title,
        ParentId = page.ParentId,
        AreaId = page.AreaId,
        DocumentType = page.DocumentType,
        Width = page.Width,
        Revision = page.Revision,
        IsArchived = page.IsArchived,
        DeletedAt = page.DeletedAt,
        CreatedAt = page.CreatedAt,
        UpdatedAt = page.UpdatedAt,
    };
}
