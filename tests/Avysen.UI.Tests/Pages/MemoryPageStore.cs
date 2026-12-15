using Avysen.Core.Pages;
using Avysen.Core.Records;

namespace Avysen.UI.Tests.Pages;

/// <summary>A page store in memory that hands out copies and checks revisions like the real one.</summary>
internal sealed class MemoryPageStore : IPageStore
{
    private readonly Dictionary<Guid, LibraryPage> _pages = [];
    private readonly Dictionary<Guid, PageContent> _contents = [];
    private readonly List<RecordLink> _links = [];
    private readonly Queue<TaskCompletionSource> _heldLists = new();
    private readonly Dictionary<Guid, AreaPageEntry> _entries = [];
    private readonly Dictionary<Guid, DateTimeOffset> _contentEdited = [];
    private readonly Dictionary<Guid, TaskCompletionSource> _heldReads = [];

    public IReadOnlyList<RecordLink> Links => _links;

    /// <summary>Makes the next content save fail as a database error would.</summary>
    public Exception? FailNextContentSave { get; set; }

    /// <summary>
    /// When set, a page update waits for it, as a slow database would, holding the revision it was given as the update
    /// sent to the database does.
    /// </summary>
    public Task? HoldPageUpdates { get; set; }

    /// <summary>When set, an Area entries save waits for it first, as a slow database would.</summary>
    public Task? HoldAreaEntrySaves { get; set; }

    /// <summary>How many Area entries saves have been asked for.</summary>
    public int AreaEntrySaves { get; private set; }

    public IEnumerable<LibraryPage> All => _pages.Values.Select(Copy);

    public IEnumerable<AreaPageEntry> AreaEntries => _entries.Values.Select(Copy);

    /// <summary>The times the live pages were listed, which is how the tree is read.</summary>
    public int Lists { get; private set; }

    public Task<IReadOnlyList<LibraryPage>> ListAsync(CancellationToken cancellationToken = default)
    {
        Lists++;
        return Task.FromResult<IReadOnlyList<LibraryPage>>(_pages.Values.Where(page => !page.IsArchived && page.DeletedAt is null).Select(Copy).ToList());
    }

    public async Task<IReadOnlyList<LibraryPage>> ListAllAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<LibraryPage> all = _pages.Values.Select(Copy).ToList();
        if (_heldLists.TryDequeue(out var held))
        {
            await held.Task;
        }

        return all;
    }

    /// <summary>
    /// Holds the next read of every page until the returned action is called, as a slow database would. It gives the pages
    /// as they were when it was asked for, as a read that began before a change does.
    /// </summary>
    public Action HoldNextListOfAll()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _heldLists.Enqueue(held);
        return held.SetResult;
    }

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

    public async Task UpdateAsync(IReadOnlyCollection<LibraryPage> pages, CancellationToken cancellationToken = default)
    {
        var expected = pages.Select(page => (Page: page, page.Revision)).ToList();
        if (HoldPageUpdates is { } hold)
        {
            await hold;
        }

        if (expected.FirstOrDefault(sent => !_pages.TryGetValue(sent.Page.Id, out var stored) || stored.Revision != sent.Revision) is { Page: { } stale })
        {
            throw new RecordConflictException(nameof(LibraryPage), stale.Id);
        }

        foreach (var (page, revision) in expected)
        {
            page.Revision = revision + 1;
            _pages[page.Id] = Copy(page);
        }
    }

    public async Task<PageContent?> FindContentAsync(Guid pageId, CancellationToken cancellationToken = default)
    {
        if (_heldReads.GetValueOrDefault(pageId) is { } held)
        {
            await held.Task;
        }

        return _contents.TryGetValue(pageId, out var content) ? Copy(content) : null;
    }

    /// <summary>
    /// Holds reads of a page's content until the returned action is called, as a slow database would. The content is read
    /// when it is let go, so what is stored in the meantime is what the read returns.
    /// </summary>
    public Action HoldContentReads(Guid pageId)
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _heldReads[pageId] = held;
        return () =>
        {
            _heldReads.Remove(pageId);
            held.SetResult();
        };
    }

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

    public Task StartFromTemplateAsync(LibraryPage page, PageContent content, CancellationToken cancellationToken = default)
    {
        if (!_pages.TryGetValue(page.Id, out var storedPage) || storedPage.Revision != page.Revision)
        {
            throw new RecordConflictException(nameof(LibraryPage), page.Id);
        }

        if ((_contents.GetValueOrDefault(content.Id)?.Revision ?? 0) != content.Revision)
        {
            throw new RecordConflictException(nameof(PageContent), content.Id);
        }

        page.Revision++;
        _pages[page.Id] = Copy(page);
        content.Revision++;
        _contents[content.Id] = Copy(content);
        _links.RemoveAll(link => link.SourceKind == RecordKind.Page && link.SourceId == content.Id);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<Guid, DateTimeOffset>> ListContentEditedAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, DateTimeOffset>>(new Dictionary<Guid, DateTimeOffset>(_contentEdited));

    /// <summary>Sets when a page was last changed, which the real store does as it saves.</summary>
    public void SetUpdatedAt(Guid id, DateTimeOffset at) => _pages[id].UpdatedAt = at;

    /// <summary>Sets when a page's content was last saved, which the real store does as it saves.</summary>
    public void SetContentEditedAt(Guid id, DateTimeOffset at) => _contentEdited[id] = at;

    public Task<IReadOnlyList<RecordLink>> ListLinksToAsync(RecordKind kind, Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RecordLink>>(_links.Where(link => link.TargetKind == kind && link.TargetId == id).ToList());

    public Task<IReadOnlyList<RecordLink>> ListLinksFromAsync(RecordKind kind, Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RecordLink>>(_links.Where(link => link.SourceKind == kind && link.SourceId == id).ToList());

    public Task<IReadOnlyList<AreaPageEntry>> ListAreaEntriesAsync(Guid areaId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AreaPageEntry>>(_entries.Values.Where(entry => entry.AreaId == areaId).Select(Copy).ToList());

    public Task<IReadOnlyList<AreaPageEntry>> ListAreaEntriesForPagesAsync(IReadOnlyCollection<Guid> pageIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AreaPageEntry>>(_entries.Values.Where(entry => pageIds.Contains(entry.PageId)).Select(Copy).ToList());

    public async Task SaveAreaEntriesAsync(
        IReadOnlyCollection<AreaPageEntry> added,
        IReadOnlyCollection<AreaPageEntry> changed,
        IReadOnlyCollection<AreaPageEntry> removed,
        CancellationToken cancellationToken = default)
    {
        AreaEntrySaves++;
        if (HoldAreaEntrySaves is { } hold)
        {
            await hold;
        }

        if (changed.Concat(removed).FirstOrDefault(entry => !_entries.TryGetValue(entry.Id, out var stored) || stored.Revision != entry.Revision) is { } stale)
        {
            throw new RecordConflictException(nameof(AreaPageEntry), stale.Id);
        }

        if (added.FirstOrDefault(entry => _entries.Values.Any(stored => stored.AreaId == entry.AreaId && stored.PageId == entry.PageId)) is { } duplicate)
        {
            throw new RecordConflictException(nameof(AreaPageEntry), duplicate.Id);
        }

        foreach (var entry in removed)
        {
            _entries.Remove(entry.Id);
        }

        foreach (var entry in changed)
        {
            entry.Revision++;
            _entries[entry.Id] = Copy(entry);
        }

        foreach (var entry in added)
        {
            entry.Id = Guid.CreateVersion7();
            entry.Revision = 1;
            _entries[entry.Id] = Copy(entry);
        }
    }

    /// <summary>Saves a page's content behind the caller's back, as another window would.</summary>
    public void ChangeContentElsewhere(Guid pageId, string json) =>
        _contents[pageId] = new PageContent { Id = pageId, Json = json, SchemaVersion = DocumentSchema.Version, Revision = (_contents.GetValueOrDefault(pageId)?.Revision ?? 0) + 1 };

    /// <summary>Changes a stored page behind the caller's back, as another window would.</summary>
    public void ChangeElsewhere(Guid id) => _pages[id].Revision++;

    private static AreaPageEntry Copy(AreaPageEntry entry) => new()
    {
        Id = entry.Id,
        AreaId = entry.AreaId,
        PageId = entry.PageId,
        Kind = entry.Kind,
        Revision = entry.Revision,
    };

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
        DocumentType = page.DocumentType,
        Width = page.Width,
        Revision = page.Revision,
        IsArchived = page.IsArchived,
        DeletedAt = page.DeletedAt,
        CreatedAt = page.CreatedAt,
        UpdatedAt = page.UpdatedAt,
    };
}
