using System.Text.Json;
using Avysen.Core.Captures;
using Avysen.Core.Pages;
using Avysen.Core.Records;
using Avysen.Core.Tasks;
using Avysen.UI.Tests.Tasks;

namespace Avysen.UI.Tests.Captures;

/// <summary>
/// A capture store in memory that hands out copies and checks revisions like the real one, and
/// stamps the created time from <paramref name="time"/> when given one.
/// </summary>
internal sealed class MemoryCaptureStore(MemoryTaskStore tasks, TimeProvider? time = null, IPageStore? pages = null) : ICaptureStore
{
    private readonly Dictionary<Guid, Capture> _captures = [];

    /// <summary>IDs in the order the captures were added, as the real store orders by creation time.</summary>
    private readonly List<Guid> _added = [];

    public List<CaptureOutput> Outputs { get; } = [];

    /// <summary>Makes the next save fail, as a broken disk would.</summary>
    public bool FailNextSave { get; set; }

    public Task<Capture?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_captures.TryGetValue(id, out var capture) && capture.DeletedAt is null ? Copy(capture) : null);

    public Task<IReadOnlyList<Capture>> ListNewAsync(CancellationToken cancellationToken = default) =>
        // Not by ID: IDs made in the same millisecond sort in random order.
        Task.FromResult<IReadOnlyList<Capture>>(_added
            .Select(id => _captures[id])
            .Where(capture => capture.State == CaptureState.New && capture.DeletedAt is null && !capture.IsArchived)
            .Select(Copy)
            .ToList());

    /// <summary>While set, adding waits for it, as a slow save would.</summary>
    public TaskCompletionSource? HoldAdds { get; set; }

    public async Task AddAsync(Capture capture, CancellationToken cancellationToken = default)
    {
        if (HoldAdds is { } hold)
        {
            await hold.Task;
        }

        Fail();
        capture.Id = Guid.CreateVersion7();
        capture.Revision = 1;
        capture.CreatedAt = capture.UpdatedAt = time?.GetUtcNow() ?? default;
        _captures[capture.Id] = Copy(capture);
        _added.Add(capture.Id);
    }

    public Task UpdateAsync(Capture capture, CancellationToken cancellationToken = default)
    {
        Fail();
        Check(capture);
        capture.Revision++;
        _captures[capture.Id] = Copy(capture);
        return Task.CompletedTask;
    }

    public async Task ProcessAsync(Capture capture, WorkTask task, IReadOnlyCollection<TaskActivity> activity, CancellationToken cancellationToken = default)
    {
        Fail();
        Check(capture);
        await tasks.AddAsync(task, activity, cancellationToken);
        capture.Revision++;
        _captures[capture.Id] = Copy(capture);
        Outputs.Add(new CaptureOutput { Id = Guid.CreateVersion7(), CaptureId = capture.Id, Kind = CaptureOutputKind.Task, RecordId = task.Id });
    }

    public async Task ProcessIntoPageAsync(Capture capture, LibraryPage page, PageContent content, IReadOnlyCollection<AreaPageEntry> areas, CancellationToken cancellationToken = default)
    {
        Fail();
        Check(capture);
        var pageStore = pages ?? throw new InvalidOperationException("This store was made without pages.");
        await pageStore.AddAsync(page, content, cancellationToken);
        foreach (var entry in areas)
        {
            entry.PageId = page.Id;
        }

        await pageStore.SaveAreaEntriesAsync(areas, [], [], cancellationToken);
        capture.Revision++;
        _captures[capture.Id] = Copy(capture);
        Outputs.Add(new CaptureOutput { Id = Guid.CreateVersion7(), CaptureId = capture.Id, Kind = CaptureOutputKind.Page, RecordId = page.Id });
    }

    public Task<Capture?> FindOriginAsync(Guid recordId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Outputs.FirstOrDefault(output => output.RecordId == recordId) is { } found ? Copy(_captures[found.CaptureId]) : null);

    /// <summary>Changes a stored capture behind the caller's back, as another window would.</summary>
    public void ChangeElsewhere(Guid id) => _captures[id].Revision++;

    private void Check(Capture capture)
    {
        if (!_captures.TryGetValue(capture.Id, out var stored) || stored.Revision != capture.Revision)
        {
            throw new RecordConflictException(nameof(Capture), capture.Id);
        }
    }

    private void Fail()
    {
        if (FailNextSave)
        {
            FailNextSave = false;
            throw new IOException("Injected failure.");
        }
    }

    private static Capture Copy(Capture capture) => JsonSerializer.Deserialize<Capture>(JsonSerializer.Serialize(capture))!;
}
