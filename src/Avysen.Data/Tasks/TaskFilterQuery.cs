using System.Linq.Expressions;
using Avysen.Core.Tasks;
using Avysen.Data.Database;
using Avysen.Data.Records;

namespace Avysen.Data.Tasks;

/// <summary>Translates a resolved <see cref="TaskQuery"/> into one EF Core query that runs in SQLite.</summary>
internal static class TaskFilterQuery
{
    public static IQueryable<WorkTask> Apply(AvysenDbContext context, TaskQuery query)
    {
        var filter = query.Filter;
        // Deleted tasks are always left out; the archived filter is switched off only when asked.
        var tasks = filter.Archived == ArchivedTasks.Hide ? context.Tasks : context.Tasks.IncludingArchived();
        if (filter.Archived == ArchivedTasks.Only)
        {
            tasks = tasks.Where(task => task.IsArchived);
        }

        // A task in an archived or deleted area is hidden with its area, without changing the
        // task, so restoring the area brings it back as it was. Archiving and deleting an area do
        // the same to its sub-areas, so checking the task's own area covers them too. The
        // subquery shares the outer query's filters, so the area's state is checked explicitly.
        tasks = tasks.Where(task => task.AreaId == null
            || context.Areas.Any(area => area.Id == task.AreaId && !area.IsArchived && area.DeletedAt == null));

        if (filter.TopLevelOnly)
        {
            tasks = tasks.Where(task => task.ParentId == null);
        }

        if (filter.Statuses.Count > 0)
        {
            var statuses = filter.Statuses.Distinct().ToList();
            tasks = tasks.Where(task => statuses.Contains(task.Status));
        }

        if (filter.Priorities.Count > 0)
        {
            var priorities = filter.Priorities.Distinct().ToList();
            tasks = tasks.Where(task => priorities.Contains(task.Priority));
        }

        if (query.AreaIds.Count > 0)
        {
            var areaIds = query.AreaIds.Distinct().ToList();
            tasks = tasks.Where(task => task.AreaId != null && areaIds.Contains(task.AreaId.Value));
        }

        if (filter.Due.Count > 0)
        {
            tasks = tasks.Where(AnyOf(filter.Due.Select(condition => DueMatches(condition, query.Today))));
        }

        if (filter.HasOpenSubtasks is { } hasOpenSubtasks)
        {
            var open = TaskFilter.OpenStatuses.ToList();
            // The subquery shares the outer query's filters, so archived subtasks are left out here explicitly.
            tasks = tasks.Where(task =>
                context.Tasks.Any(subtask => subtask.ParentId == task.Id && !subtask.IsArchived && open.Contains(subtask.Status)) == hasOpenSubtasks);
        }

        return Sort(tasks, filter.Sort);
    }

    private static Expression<Func<WorkTask, bool>> DueMatches(DueCondition condition, DateOnly today)
    {
        if (condition.DatesFrom(today) is not var (from, to))
        {
            return task => task.DueDate == null;
        }

        return (from, to) switch
        {
            ({ } start, { } end) => task => task.DueDate >= start && task.DueDate <= end,
            ({ } start, null) => task => task.DueDate >= start,
            (null, { } end) => task => task.DueDate <= end,
            _ => task => task.DueDate != null,
        };
    }

    private static IQueryable<WorkTask> Sort(IQueryable<WorkTask> tasks, TaskSort sort)
    {
        var descending = sort.Descending;
        var ordered = sort.Field switch
        {
            // Tasks without a date go last either way; on one day, date-only tasks come before timed ones.
            TaskSortField.DueDate => tasks.OrderBy(task => task.DueDate == null)
                .ThenBy(task => task.DueDate, descending)
                .ThenBy(task => task.DueAt != null)
                .ThenBy(task => task.DueAt, descending),
            TaskSortField.Priority => tasks.OrderBy(task => task.Priority, descending),
            TaskSortField.Manual => tasks.OrderBy(task => task.Position, descending),
            TaskSortField.Updated => tasks.OrderBy(task => task.UpdatedAt, descending),
            _ => tasks.OrderBy(task => task.CreatedAt, descending),
        };

        return ordered.ThenBy(task => task.CreatedAt).ThenBy(task => task.Id);
    }

    private static IOrderedQueryable<WorkTask> OrderBy<TKey>(this IQueryable<WorkTask> tasks, Expression<Func<WorkTask, TKey>> key, bool descending) =>
        descending ? tasks.OrderByDescending(key) : tasks.OrderBy(key);

    private static IOrderedQueryable<WorkTask> ThenBy<TKey>(this IOrderedQueryable<WorkTask> tasks, Expression<Func<WorkTask, TKey>> key, bool descending) =>
        descending ? tasks.ThenByDescending(key) : tasks.ThenBy(key);

    private static Expression<Func<WorkTask, bool>> AnyOf(IEnumerable<Expression<Func<WorkTask, bool>>> conditions)
    {
        var task = Expression.Parameter(typeof(WorkTask), "task");
        var body = conditions
            .Select(condition => new ReplaceParameter(condition.Parameters[0], task).Visit(condition.Body))
            .Aggregate(Expression.OrElse);
        return Expression.Lambda<Func<WorkTask, bool>>(body, task);
    }

    private sealed class ReplaceParameter(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }
}
