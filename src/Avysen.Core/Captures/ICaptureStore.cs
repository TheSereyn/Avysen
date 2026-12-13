using Avysen.Core.Pages;
using Avysen.Core.Tasks;

namespace Avysen.Core.Captures;

/// <summary>Stores captures and what processing them produced (decision 0014).</summary>
public interface ICaptureStore
{
    /// <summary>A capture in any state, or null if it doesn't exist or is deleted.</summary>
    Task<Capture?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The new captures, oldest first: the Inbox.</summary>
    Task<IReadOnlyList<Capture>> ListNewAsync(CancellationToken cancellationToken = default);

    Task AddAsync(Capture capture, CancellationToken cancellationToken = default);

    /// <summary>Saves a change to a capture's state.</summary>
    /// <exception cref="Records.RecordConflictException">It was changed since it was read; nothing was saved.</exception>
    Task UpdateAsync(Capture capture, CancellationToken cancellationToken = default);

    /// <summary>
    /// In one transaction: adds the task and its first activity entries, saves the capture's new state
    /// and records the task as the capture's output.
    /// </summary>
    /// <exception cref="Records.RecordConflictException">The capture was changed since it was read; nothing was saved.</exception>
    Task ProcessAsync(Capture capture, WorkTask task, IReadOnlyCollection<TaskActivity> activity, CancellationToken cancellationToken = default);

    /// <summary>
    /// In one transaction: adds the page, its content and its Area entries, saves the capture's new state and
    /// records the page as the capture's output. The content and entries take the page's new ID.
    /// </summary>
    /// <exception cref="Records.RecordConflictException">The capture was changed since it was read; nothing was saved.</exception>
    Task ProcessIntoPageAsync(Capture capture, LibraryPage page, PageContent content, IReadOnlyCollection<AreaPageEntry> areas, CancellationToken cancellationToken = default);

    /// <summary>The capture that produced a record, or null if it didn't come from one.</summary>
    Task<Capture?> FindOriginAsync(Guid recordId, CancellationToken cancellationToken = default);
}
