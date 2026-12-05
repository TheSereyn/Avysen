using Avysen.Core.Tasks;
using Avysen.Data.Database;
using Avysen.Data.Records;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Tasks;

public sealed class TaskStore(IDbContextFactory<AvysenDbContext> contextFactory) : ITaskStore
{
    public async Task<WorkTask?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Tasks.AsNoTracking().SingleOrDefaultAsync(task => task.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<WorkTask>> ListAsync(Guid? areaId = null, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var tasks = context.Tasks.AsNoTracking().Where(task => task.ParentId == null);
        if (areaId is { } id)
        {
            tasks = tasks.Where(task => task.AreaId == id);
        }

        return await tasks.OrderBy(task => task.CreatedAt).ThenBy(task => task.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WorkTask>> QueryAsync(TaskQuery query, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await TaskFilterQuery.Apply(context, query).AsNoTracking().ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WorkTask>> ListSubtasksAsync(Guid parentId, bool includingDeleted = false, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var tasks = includingDeleted ? context.Tasks.IncludingDeleted() : context.Tasks;
        return await tasks.AsNoTracking()
            .Where(task => task.ParentId == parentId)
            .OrderBy(task => task.CreatedAt).ThenBy(task => task.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(WorkTask task, IReadOnlyCollection<TaskActivity> activity, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.Tasks.Add(task);
        foreach (var entry in activity)
        {
            entry.TaskId = task.Id;
        }

        context.TaskActivity.AddRange(activity);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(IReadOnlyCollection<WorkTask> tasks, IReadOnlyCollection<TaskActivity> activity, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.Tasks.UpdateRange(tasks);
        context.TaskActivity.AddRange(activity);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TaskActivity>> ListActivityAsync(Guid taskId, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        // The log of a task in the trash is still its log.
        return await context.TaskActivity.IncludingDeleted().AsNoTracking()
            .Where(entry => entry.TaskId == taskId)
            // Entries saved together share a time; their kind keeps them in the order they happen.
            .OrderBy(entry => entry.CreatedAt)
            .ThenBy(entry => entry.Kind)
            .ToListAsync(cancellationToken);
    }
}
