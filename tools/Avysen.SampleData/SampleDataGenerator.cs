using Avysen.Core.Areas;
using Avysen.Core.Captures;
using Avysen.Core.Pages;
using Avysen.Core.Tasks;

namespace Avysen.SampleData;

/// <summary>
/// Writes synthetic areas, tasks and captures through the application services, as a person using
/// the app would, so every record follows the app's rules and has its activity log. The clock moves
/// through the last six months while it works: tasks are created, started, completed and deleted on
/// different days, some come from processing captures, and open tasks are due around today. A few
/// recent captures are left in the Inbox. Pages, when asked for, are a tree several levels deep, made
/// over the same months, with some of them about an area.
/// </summary>
internal sealed class SampleDataGenerator(AreaService areas, TaskService tasks, CaptureService captures, PageService pages, SampleClock clock, Random random)
{
    /// <summary>How many levels the page tree goes down to, the top level being the first.</summary>
    public const int MaxPageDepth = 6;

    /// <summary>How far back the generated history starts.</summary>
    public static readonly TimeSpan History = TimeSpan.FromDays(180);

    private readonly List<Step> _steps = [];
    private int _captures;
    private DateTimeOffset _last;

    /// <summary>Creates the area tree, then <paramref name="taskCount"/> tasks, subtasks included, and <paramref name="pageCount"/> pages.</summary>
    /// <param name="taskCount">The number of tasks, subtasks included.</param>
    /// <param name="pageCount">The number of pages.</param>
    /// <param name="now">The end of the history, normally the current time.</param>
    /// <param name="cancellationToken">Stops the generator between tasks.</param>
    public async Task<SampleSummary> GenerateAsync(int taskCount, int pageCount, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var start = now - History;
        // Every step happens a minute or more before now, so the clock's millisecond steps never pass it.
        _last = now - TimeSpan.FromMinutes(1);
        clock.MoveTo(start);
        var tree = await CreateAreasAsync(cancellationToken);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, clock.LocalTimeZone).DateTime);

        var planned = 0;
        while (planned < taskCount)
        {
            planned += PlanTask(tree, start, now, today, taskCount - planned);
        }

        PlanInbox(taskCount, start, now);
        PlanPages(pageCount, tree.SelectMany(entry => entry.SubAreas.Prepend(entry.Area)).ToArray(), start, now);

        // Each step runs at its own time, in time order, so later steps see the state earlier ones left.
        foreach (var step in _steps.OrderBy(step => step.At).ThenBy(step => step.Order))
        {
            cancellationToken.ThrowIfCancellationRequested();
            clock.MoveTo(step.At);
            await step.Run(cancellationToken);
        }

        clock.MoveTo(now);
        return new SampleSummary(tree.Sum(theme => 1 + theme.SubAreas.Length), planned, _captures, pageCount);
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
                subAreas.Add(await areas.CreateAsync(name, area.Id, cancellationToken: cancellationToken));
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
        if (random.NextDouble() < 0.1)
        {
            // Captured first, then processed into the task in the Inbox.
            var text = details.Notes.Length > 0 ? $"{title}\n{details.Notes}" : title;
            var capture = new PlannedCapture();
            Add(Max(start, created - TimeSpan.FromMinutes(random.Next(10, 3 * 24 * 60))), async cancellationToken =>
                capture.Capture = await captures.CaptureAsync(text, cancellationToken: cancellationToken));
            Add(created, async cancellationToken =>
                task.Id = (await captures.ProcessIntoTaskAsync(capture.Capture!, details, cancellationToken)).Id);
            _captures++;
        }
        else
        {
            Add(created, async cancellationToken => task.Id = (await tasks.CreateAsync(details, cancellationToken)).Id);
        }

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

    /// <summary>
    /// Captures that never became tasks: some discarded along the way, and a few from the last ten
    /// days still waiting in the Inbox, some with a link.
    /// </summary>
    private void PlanInbox(int taskCount, DateTimeOffset start, DateTimeOffset now)
    {
        for (var i = 0; i < Math.Max(1, taskCount / 100); i++)
        {
            var capturedAt = Between(start, now - TimeSpan.FromDays(1));
            var capture = new PlannedCapture();
            var text = Pick(SampleText.Loose);
            Add(capturedAt, async cancellationToken => capture.Capture = await captures.CaptureAsync(text, cancellationToken: cancellationToken));
            Add(Between(capturedAt, now), async cancellationToken => await captures.DiscardAsync(capture.Capture!, cancellationToken));
        }

        for (var i = 0; i < Math.Clamp(taskCount / 40, 3, 60); i++)
        {
            var theme = Pick(SampleText.Areas);
            var text = random.NextDouble() < 0.7 ? Pick(theme.Titles) : Pick(SampleText.Loose);
            var link = random.NextDouble() < 0.15 ? $"https://example.com/{theme.Name.ToLowerInvariant()}/{random.Next(1000, 9999)}" : null;
            Add(Between(now - TimeSpan.FromDays(10), now - TimeSpan.FromMinutes(1)), async cancellationToken =>
                await captures.CaptureAsync(text, link, cancellationToken));
        }

        _captures += Math.Max(1, taskCount / 100) + Math.Clamp(taskCount / 40, 3, 60);
    }

    /// <summary>
    /// Plans <paramref name="count"/> pages in a tree. The first few nest one inside another, so that a tree
    /// of any size is at least a few levels deep; after that each page goes under a random earlier page, or
    /// at the top level now and then, down to <see cref="MaxPageDepth"/> levels. About half of the top-level
    /// pages are added to an Area, bringing the pages under them, and a few nested ones are added to another. The
    /// first page is in two Areas, and the third, inside it, is hidden in one of them; now and then another page
    /// is hidden in an Area a page above it brings it into.
    /// </summary>
    private void PlanPages(int count, Area[] areaChoices, DateTimeOffset start, DateTimeOffset now)
    {
        var created = Enumerable.Range(0, count).Select(_ => Between(start, now - TimeSpan.FromMinutes(5))).Order().ToArray();
        var planned = new List<PlannedPage>();
        foreach (var at in created)
        {
            var index = planned.Count;
            var parent = planned.Count switch
            {
                0 => null,
                < 4 => planned[^1],
                _ => random.NextDouble() < 0.1 ? null : PickParent(planned),
            };
            var page = new PlannedPage(parent is null ? 0 : parent.Depth + 1, parent?.Areas ?? []);
            var title = $"{Pick(SampleText.PageKinds)} {Pick(SampleText.PageSubjects)}";
            var type = Weighted((DocumentType.Note, 55), (DocumentType.Reference, 15), (DocumentType.Meeting, 15), (DocumentType.Journal, 5), (DocumentType.Decision, 10));
            Add(at, async cancellationToken =>
                page.Page = await pages.CreateAsync(title, parent?.Page!.Id, type, cancellationToken));
            planned.Add(page);

            // The Areas the page comes into through the page above it, before any are added here.
            var inherited = page.Areas.ToList();
            Area[] added = index == 0 && areaChoices.Length > 1
                ? TwoOf(areaChoices)
                : (parent, random.NextDouble()) switch
                {
                    (null, < 0.55) or (not null, < 0.08) => [Pick(areaChoices)],
                    _ => [],
                };
            foreach (var area in added.Where(area => !page.Areas.Contains(area.Id)))
            {
                page.Areas.Add(area.Id);
                Add(at, async cancellationToken => await pages.AddToAreaAsync(page.Page!, area.Id, cancellationToken));
            }

            if (inherited.Count > 0 && (index == 2 || random.NextDouble() < 0.05))
            {
                var hidden = inherited[random.Next(inherited.Count)];
                page.Areas.Remove(hidden);
                Add(at, async cancellationToken => await pages.HideInAreaAsync(page.Page!, hidden, cancellationToken));
            }
        }
    }

    /// <summary>Two different Areas.</summary>
    private Area[] TwoOf(Area[] choices)
    {
        var first = Pick(choices);
        Area second;
        do
        {
            second = Pick(choices);
        }
        while (second == first);
        return [first, second];
    }

    private PlannedPage PickParent(List<PlannedPage> planned)
    {
        // Pages already at the deepest level can't hold more; the first few are never that deep.
        PlannedPage parent;
        do
        {
            parent = planned[random.Next(planned.Count)];
        }
        while (parent.Depth >= MaxPageDepth - 1);
        return parent;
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

    private void Add(DateTimeOffset at, Func<CancellationToken, Task> run) => _steps.Add(new Step(Min(at, _last), _steps.Count, run));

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

    /// <summary>
    /// A page to be made, how far down the tree it is, and the Areas it will be in, starting with those of the page
    /// above it; the page is known once its step has run.
    /// </summary>
    private sealed class PlannedPage(int depth, IEnumerable<Guid> areas)
    {
        public int Depth { get; } = depth;

        public List<Guid> Areas { get; } = [.. areas];

        public LibraryPage? Page { get; set; }
    }

    /// <summary>A capture to be made; known once its step has run.</summary>
    private sealed class PlannedCapture
    {
        public Capture? Capture { get; set; }
    }

    private sealed record Step(DateTimeOffset At, int Order, Func<CancellationToken, Task> Run);
}

/// <summary>What the generator wrote.</summary>
internal sealed record SampleSummary(int Areas, int Tasks, int Captures, int Pages = 0);
