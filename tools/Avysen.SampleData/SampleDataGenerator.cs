using Avysen.Core.Areas;
using Avysen.Core.Tasks;

namespace Avysen.SampleData;

/// <summary>
/// Writes synthetic areas and tasks through the application services, as a person using the app
/// would, so every record follows the app's rules and has its activity log. The clock moves through
/// the last six months while it works: tasks are created, started, completed and deleted on
/// different days, and open tasks are due around today.
/// </summary>
internal sealed class SampleDataGenerator(AreaService areas, TaskService tasks, SampleClock clock, Random random)
{
    /// <summary>How far back the generated history starts.</summary>
    public static readonly TimeSpan History = TimeSpan.FromDays(180);

    private readonly List<Step> _steps = [];

    /// <summary>Creates the area tree, then <paramref name="taskCount"/> tasks, subtasks included.</summary>
    /// <param name="taskCount">The number of tasks, subtasks included.</param>
    /// <param name="now">The end of the history, normally the current time.</param>
    /// <param name="cancellationToken">Stops the generator between tasks.</param>
    public async Task<SampleSummary> GenerateAsync(int taskCount, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var start = now - History;
        clock.MoveTo(start);
        var tree = await CreateAreasAsync(cancellationToken);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, clock.LocalTimeZone).DateTime);

        var planned = 0;
        while (planned < taskCount)
        {
            planned += PlanTask(tree, start, now, today, taskCount - planned);
        }

        // Each step runs at its own time, in time order, so later steps see the state earlier ones left.
        foreach (var step in _steps.OrderBy(step => step.At).ThenBy(step => step.Order))
        {
            cancellationToken.ThrowIfCancellationRequested();
            clock.MoveTo(step.At);
            await step.Run(cancellationToken);
        }

        clock.MoveTo(now);
        return new SampleSummary(tree.Sum(theme => 1 + theme.SubAreas.Length), planned);
    }

    private async Task<List<(AreaTheme Theme, Area Area, Area[] SubAreas)>> CreateAreasAsync(CancellationToken cancellationToken)
    {
        var tree = new List<(AreaTheme, Area, Area[])>();
        foreach (var theme in SampleText.Areas)
        {
            var area = await areas.CreateAsync(theme.Name, cancellationToken: cancellationToken);
            var subAreas = new List<Area>();
            foreach (var name in theme.SubAreas)
            {
                subAreas.Add(await areas.CreateAsync(name, area.Id, cancellationToken));
            }

            tree.Add((theme, area, [.. subAreas]));
        }

        return tree;
    }

    /// <summary>Plans one top-level task and its subtasks, using at most <paramref name="room"/> tasks. Returns how many it used.</summary>
    private int PlanTask(List<(AreaTheme Theme, Area Area, Area[] SubAreas)> tree, DateTimeOffset start, DateTimeOffset now, DateOnly today, int room)
    {
        var created = Between(start, now - TimeSpan.FromMinutes(10));
        var age = now - created;

        string title;
        Guid? areaId = null;
        if (random.NextDouble() < 0.85)
        {
            var (theme, area, subAreas) = tree[random.Next(tree.Count)];
            title = Pick(theme.Titles);
            areaId = subAreas.Length > 0 && random.NextDouble() < 0.6 ? Pick(subAreas).Id : area.Id;
        }
        else
        {
            title = Pick(SampleText.Loose);
        }

        // Older tasks are more likely to be finished; about one in twelve finished tasks was cancelled.
        var closed = random.NextDouble() < Math.Min(0.9, age.TotalDays / 45);
        var finalStatus = closed
            ? random.NextDouble() < 1.0 / 12 ? WorkTaskStatus.Cancelled : WorkTaskStatus.Done
            : Weighted((WorkTaskStatus.ToDo, 70), (WorkTaskStatus.InProgress, 15), (WorkTaskStatus.Waiting, 15));
        var statusAt = finalStatus == WorkTaskStatus.ToDo
            ? (DateTimeOffset?)null
            : Between(created + TimeSpan.FromMinutes(5), closed ? now : Min(now, created + TimeSpan.FromDays(7)));
        var ends = statusAt is { } at && closed ? at : now;
        var deletedAt = random.NextDouble() < 0.015 ? Between(ends, now) : (DateTimeOffset?)null;

        var due = closed ? DueWhenClosed(statusAt!.Value) : DueWhenOpen(today, created);
        TimeOnly? dueTime = due is not null && random.NextDouble() < 0.2
            ? new TimeOnly(random.Next(8, 19), random.Next(2) * 30)
            : null;

        var details = new TaskDetails(
            title,
            random.NextDouble() < 0.2 ? Pick(SampleText.Notes) : "",
            WorkTaskStatus.ToDo,
            Weighted((Priority.None, 50), (Priority.Low, 20), (Priority.Medium, 20), (Priority.High, 10)),
            due,
            dueTime,
            areaId);

        var subtaskCount = room >= 3 && random.NextDouble() < 0.07 ? Math.Min(random.Next(2, 6), room - 1) : 0;
        var task = new Planned();
        Add(created, async cancellationToken => task.Id = (await tasks.CreateAsync(details, cancellationToken)).Id);

        var steps = SampleText.Steps.OrderBy(_ => random.Next()).Take(subtaskCount).ToArray();
        var subtaskCreated = created;
        foreach (var step in steps)
        {
            subtaskCreated = Min(subtaskCreated + TimeSpan.FromMinutes(random.Next(1, 30)), ends);
            var subtask = new Planned();
            Add(subtaskCreated, async cancellationToken =>
                subtask.Id = (await tasks.CreateSubtaskAsync(await FindAsync(task, cancellationToken), step, cancellationToken)).Id);

            // Some steps are ticked off along the way; completing the parent completes the rest.
            if (random.NextDouble() < (closed ? 0.6 : 0.4))
            {
                Add(Between(subtaskCreated, ends), async cancellationToken =>
                    await tasks.SetStatusAsync(await FindAsync(subtask, cancellationToken), WorkTaskStatus.Done, cancellationToken: cancellationToken));
            }
        }

        if (statusAt is { } changed)
        {
            Add(Max(changed, subtaskCreated), async cancellationToken =>
                await tasks.SetStatusAsync(await FindAsync(task, cancellationToken), finalStatus, completeOpenSubtasks: true, cancellationToken));
        }

        if (deletedAt is { } deleted)
        {
            Add(Max(deleted, subtaskCreated), async cancellationToken =>
                await tasks.DeleteAsync(await FindAsync(task, cancellationToken), cancellationToken));
        }

        return 1 + subtaskCount;
    }

    /// <summary>Most open tasks have a date: some overdue, some today, most in the next few weeks.</summary>
    private DateOnly? DueWhenOpen(DateOnly today, DateTimeOffset created)
    {
        if (random.NextDouble() < 0.4)
        {
            return null;
        }

        var createdOn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(created, clock.LocalTimeZone).DateTime);
        var roll = random.NextDouble();
        var due = roll < 0.25 ? today.AddDays(-random.Next(1, 22))
            : roll < 0.4 ? today
            : today.AddDays(1 + (int)(59 * Math.Pow(random.NextDouble(), 2)));
        return due < createdOn ? createdOn : due;
    }

    /// <summary>Some finished tasks had a date, near the day they were finished.</summary>
    private DateOnly? DueWhenClosed(DateTimeOffset closedAt) =>
        random.NextDouble() < 0.4
            ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(closedAt, clock.LocalTimeZone).DateTime).AddDays(random.Next(-3, 4))
            : null;

    private async Task<WorkTask> FindAsync(Planned planned, CancellationToken cancellationToken) =>
        await tasks.FindAsync(planned.Id, cancellationToken)
            ?? throw new InvalidOperationException("A generated task was not found.");

    private void Add(DateTimeOffset at, Func<CancellationToken, Task> run) => _steps.Add(new Step(at, _steps.Count, run));

    private DateTimeOffset Between(DateTimeOffset from, DateTimeOffset to) =>
        to <= from ? from : from + (to - from) * random.NextDouble();

    private T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];

    private T Weighted<T>(params (T Value, int Weight)[] choices)
    {
        var roll = random.Next(choices.Sum(choice => choice.Weight));
        foreach (var (value, weight) in choices)
        {
            if (roll < weight)
            {
                return value;
            }

            roll -= weight;
        }

        return choices[^1].Value;
    }

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    /// <summary>A task to be created; its ID is known once its creation step has run.</summary>
    private sealed class Planned
    {
        public Guid Id { get; set; }
    }

    private sealed record Step(DateTimeOffset At, int Order, Func<CancellationToken, Task> Run);
}

/// <summary>What the generator wrote.</summary>
internal sealed record SampleSummary(int Areas, int Tasks);
