using Avysen.Core.Captures;
using Avysen.Core.Pages;
using Avysen.Core.Tasks;
using Avysen.Data.Database;
using Avysen.Data.Records;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Captures;

public sealed class CaptureStore(IDbContextFactory<AvysenDbContext> contextFactory) : ICaptureStore
{
    public async Task<Capture?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Captures.AsNoTracking().SingleOrDefaultAsync(capture => capture.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<Capture>> ListNewAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Captures.AsNoTracking()
            .Where(capture => capture.State == CaptureState.New)
            .OrderBy(capture => capture.CreatedAt).ThenBy(capture => capture.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(Capture capture, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.Captures.Add(capture);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Capture capture, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.Captures.Update(capture);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task ProcessAsync(Capture capture, WorkTask task, IReadOnlyCollection<TaskActivity> activity, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        // Adding gives the task its ID, which the activity entries and the output then refer to.
        context.Tasks.Add(task);
        foreach (var entry in activity)
        {
            entry.TaskId = task.Id;
        }

        context.TaskActivity.AddRange(activity);
        context.Captures.Update(capture);
        context.CaptureOutputs.Add(new CaptureOutput { CaptureId = capture.Id, Kind = CaptureOutputKind.Task, RecordId = task.Id });
        // One SaveChanges is one transaction: all of it is written, or none of it.
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task ProcessIntoPageAsync(Capture capture, LibraryPage page, PageContent content, IReadOnlyCollection<AreaPageEntry> areas, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        // Adding gives the page its ID, which its content, its Area entries and the output then refer to.
        context.Pages.Add(page);
        content.Id = page.Id;
        context.PageContents.Add(content);
        foreach (var entry in areas)
        {
            entry.PageId = page.Id;
        }

        context.AreaPages.AddRange(areas);
        context.Captures.Update(capture);
        context.CaptureOutputs.Add(new CaptureOutput { CaptureId = capture.Id, Kind = CaptureOutputKind.Page, RecordId = page.Id });
        // One SaveChanges is one transaction: all of it is written, or none of it.
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<Capture?> FindOriginAsync(Guid recordId, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.CaptureOutputs.AsNoTracking()
            .Where(output => output.RecordId == recordId)
            .Join(context.Captures.IncludingArchived(), output => output.CaptureId, capture => capture.Id, (_, capture) => capture)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
