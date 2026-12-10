using Avysen.Core.Pages;
using Avysen.Core.Records;

namespace Avysen.Core.Tests.Pages;

/// <summary>A page store in memory that hands out copies and checks revisions like the real one.</summary>
internal sealed class MemoryPageStore : IPageStore
{
    private readonly Dictionary<Guid, LibraryPage> _pages = [];
    private readonly Dictionary<Guid, PageContent> _contents = [];
    private readonly List<RecordLink> _links = [];

    public IReadOnlyList<RecordLink> Links => _links;

    /// <summary>Makes the next content save fail as a database error would.</summary>
    public Exception? FailNextContentSave { get; set; }

    public IEnumerable<LibraryPage> All => _pages.Values.Select(Copy);

    public Task<IReadOnlyList<LibraryPage>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<LibraryPage>>(_pages.Values.Where(page => !page.IsArchived && page.DeletedAt is null).Select(Copy).ToList());

    public Task<LibraryPage?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_pages.TryGetValue(id, out var page) ? Copy(page) : null);

    public Task AddAsync(LibraryPage page, PageContent? content = null, CancellationToken cancellationToken = default)
    {
        page.Id = Guid.CreateVersion7();
        page.Revision = 1;
        _pages[page.Id] = Copy(page);
        if (content is not null)
        {
            content.Id = page.Id;
            content.Revision = 1;
            _contents[page.Id] = Copy(content);
        }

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

    public Task<PageContent?> FindContentAsync(Guid pageId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_contents.TryGetValue(pageId, out var content) ? Copy(content) : null);

    public Task SaveContentAsync(PageContent content, IReadOnlyCollection<RecordLink> links, CancellationToken cancellationToken = default)
    {
        if (FailNextContentSave is { } failure)
        {
            FailNextContentSave = null;
            throw failure;
        }

        var stored = _contents.GetValueOrDefault(content.Id);
        if ((stored?.Revision ?? 0) != content.Revision)
        {
            throw new RecordConflictException(nameof(PageContent), content.Id);
        }

        content.Revision++;
        _contents[content.Id] = Copy(content);
        _links.RemoveAll(link => link.SourceKind == RecordKind.Page && link.SourceId == content.Id);
        _links.AddRange(links);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<RecordLink>> ListLinksToAsync(RecordKind kind, Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RecordLink>>(_links.Where(link => link.TargetKind == kind && link.TargetId == id).ToList());

    public Task<IReadOnlyList<RecordLink>> ListLinksFromAsync(RecordKind kind, Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RecordLink>>(_links.Where(link => link.SourceKind == kind && link.SourceId == id).ToList());

    /// <summary>Saves a page's content behind the caller's back, as another window would.</summary>
    public void ChangeContentElsewhere(Guid pageId, string json) =>
        _contents[pageId] = new PageContent { Id = pageId, Json = json, SchemaVersion = DocumentSchema.Version, Revision = (_contents.GetValueOrDefault(pageId)?.Revision ?? 0) + 1 };

    /// <summary>Changes a stored page behind the caller's back, as another window would.</summary>
    public void ChangeElsewhere(Guid id) => _pages[id].Revision++;

    private static PageContent Copy(PageContent content) => new()
    {
        Id = content.Id,
        Json = content.Json,
        SchemaVersion = content.SchemaVersion,
        Revision = content.Revision,
    };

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
