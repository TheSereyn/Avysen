using Avysen.Core.Captures;
using Avysen.Core.Pages;
using Avysen.Core.Tasks;
using Avysen.Data.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TUnit.Assertions.Enums;

namespace Avysen.SampleData.Tests;

public class SampleDataTests
{
    private static readonly DateTimeOffset _now = new(2026, 7, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo _london = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
    private static readonly DateOnly _today = new(2026, 7, 1);

    [Test]
    public async Task Fills_a_new_data_directory_with_the_requested_number_of_tasks()
    {
        using var directory = new TemporaryDirectory();

        var summary = await SampleData.FillAsync(new SampleOptions(directory.Path, 300, 1), _now, _london);

        await using var context = directory.CreateDbContext();
        await Assert.That(summary.Areas).IsEqualTo(14);
        await Assert.That(summary.Tasks).IsEqualTo(300);
        await Assert.That(await context.Captures.IgnoreQueryFilters().CountAsync()).IsEqualTo(summary.Captures);
        await Assert.That(await context.Tasks.IgnoreQueryFilters().CountAsync()).IsEqualTo(300);
        await Assert.That(await context.Areas.CountAsync()).IsEqualTo(14);
        await Assert.That(await context.Areas.CountAsync(area => area.ParentId != null)).IsEqualTo(8);
        await Assert.That(await context.Areas.Select(area => area.Colour).Distinct().CountAsync()).IsEqualTo(8);
    }

    [Test]
    public async Task Gives_a_realistic_mix_of_tasks()
    {
        using var directory = new TemporaryDirectory();
        await SampleData.FillAsync(new SampleOptions(directory.Path, 1000, 1), _now, _london);

        await using var context = directory.CreateDbContext();
        var tasks = await context.Tasks.IgnoreQueryFilters().ToListAsync();
        var live = tasks.Where(task => task.DeletedAt is null).ToList();

        // Every status, priority and kind of due date the views show is there.
        await Assert.That(live.Select(task => task.Status).Distinct().Count()).IsEqualTo(5);
        await Assert.That(live.Select(task => task.Priority).Distinct().Count()).IsEqualTo(4);
        var open = live.Where(task => task.IsOpen).ToList();
        await Assert.That(open.Any(task => task.DueDate < _today)).IsTrue();
        await Assert.That(open.Any(task => task.DueDate == _today)).IsTrue();
        await Assert.That(open.Any(task => task.DueDate > _today)).IsTrue();
        await Assert.That(open.Any(task => task.DueDate is null)).IsTrue();
        await Assert.That(live.Any(task => task.DueAt is not null)).IsTrue();
        await Assert.That(live.Any(task => task.ParentId is not null)).IsTrue();
        await Assert.That(live.Any(task => task.AreaId is null)).IsTrue();
        await Assert.That(tasks.Any(task => task.DeletedAt is not null)).IsTrue();

        // History spreads over the last six months, and finishing happens after creating.
        await Assert.That(tasks.Min(task => task.CreatedAt)).IsLessThan(_now - TimeSpan.FromDays(150));
        await Assert.That(tasks.Max(task => task.UpdatedAt)).IsLessThanOrEqualTo(_now);
        await Assert.That(tasks.Where(task => task.CompletedAt is not null).All(task => task.CompletedAt > task.CreatedAt)).IsTrue();
        await Assert.That(live.Where(task => task.Status == WorkTaskStatus.Done).All(task => task.CompletedAt is not null)).IsTrue();
    }

    [Test]
    public async Task Follows_the_app_rules()
    {
        using var directory = new TemporaryDirectory();
        await SampleData.FillAsync(new SampleOptions(directory.Path, 1000, 2), _now, _london);

        await using var context = directory.CreateDbContext();
        var tasks = await context.Tasks.IgnoreQueryFilters().ToDictionaryAsync(task => task.Id);
        var subtasks = tasks.Values.Where(task => task.ParentId is not null).ToList();

        // Subtasks sit one level deep, in their parent's area, and a finished parent has none open.
        await Assert.That(subtasks.All(subtask => tasks[subtask.ParentId!.Value].ParentId is null)).IsTrue();
        await Assert.That(subtasks.All(subtask => subtask.AreaId == tasks[subtask.ParentId!.Value].AreaId)).IsTrue();
        await Assert.That(subtasks
            .Where(subtask => tasks[subtask.ParentId!.Value].Status == WorkTaskStatus.Done)
            .All(subtask => !subtask.IsOpen)).IsTrue();

        // Every task was created through the task service, which logs it.
        var created = await context.TaskActivity.CountAsync(entry => entry.Kind == TaskActivityKind.Created);
        await Assert.That(created).IsEqualTo(tasks.Count);
    }

    [Test]
    public async Task Leaves_recent_captures_in_the_inbox_and_processes_others_into_tasks()
    {
        using var directory = new TemporaryDirectory();
        await SampleData.FillAsync(new SampleOptions(directory.Path, 1000, 1), _now, _london);

        await using var context = directory.CreateDbContext();
        var captures = await context.Captures.ToListAsync();
        var inbox = captures.Where(capture => capture.State == CaptureState.New).ToList();
        await Assert.That(inbox.Count).IsEqualTo(25);
        await Assert.That(inbox.All(capture => capture.CreatedAt >= _now - TimeSpan.FromDays(10))).IsTrue();
        await Assert.That(inbox.Any(capture => capture.Link is not null)).IsTrue();
        await Assert.That(captures.Count(capture => capture.State == CaptureState.Discarded)).IsEqualTo(10);

        // Each processed capture produced one task, made after it was captured.
        var processed = captures.Where(capture => capture.State == CaptureState.Processed).ToList();
        await Assert.That(processed).IsNotEmpty();
        var outputs = await context.CaptureOutputs.ToListAsync();
        await Assert.That(outputs.Select(output => output.CaptureId).Order()).IsEquivalentTo(processed.Select(capture => capture.Id).Order(), CollectionOrdering.Matching);
        var tasks = await context.Tasks.IgnoreQueryFilters().ToDictionaryAsync(task => task.Id);
        await Assert.That(outputs.All(output => tasks.ContainsKey(output.RecordId))).IsTrue();
        await Assert.That(processed.All(capture => capture.ProcessedAt > capture.CreatedAt)).IsTrue();
    }

    [Test]
    public async Task The_same_seed_gives_the_same_tasks()
    {
        using var first = new TemporaryDirectory();
        using var second = new TemporaryDirectory();
        using var other = new TemporaryDirectory();

        await SampleData.FillAsync(new SampleOptions(first.Path, 200, 7), _now, _london);
        await SampleData.FillAsync(new SampleOptions(second.Path, 200, 7), _now, _london);
        await SampleData.FillAsync(new SampleOptions(other.Path, 200, 8), _now, _london);

        await Assert.That(await first.DescribeAsync()).IsEquivalentTo(await second.DescribeAsync(), CollectionOrdering.Matching);
        await Assert.That(await first.DescribeAsync()).IsNotEquivalentTo(await other.DescribeAsync(), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Makes_no_pages_unless_asked_to()
    {
        using var directory = new TemporaryDirectory();

        var summary = await SampleData.FillAsync(new SampleOptions(directory.Path, 50, 1), _now, _london);

        await using var context = directory.CreateDbContext();
        await Assert.That(summary.Pages).IsEqualTo(0);
        await Assert.That(await context.Pages.IgnoreQueryFilters().CountAsync()).IsEqualTo(0);
    }

    [Test]
    public async Task Makes_a_tree_of_pages_several_levels_deep_with_some_in_areas()
    {
        using var directory = new TemporaryDirectory();

        var summary = await SampleData.FillAsync(new SampleOptions(directory.Path, 20, 1, Pages: 300), _now, _london);

        await using var context = directory.CreateDbContext();
        var pages = await context.Pages.IgnoreQueryFilters().ToDictionaryAsync(page => page.Id);
        var areaIds = (await context.Areas.Select(area => area.Id).ToListAsync()).ToHashSet();
        await Assert.That(summary.Pages).IsEqualTo(300);
        await Assert.That(pages.Count).IsEqualTo(300);

        int Depth(LibraryPage page) => page.ParentId is { } parent ? 1 + Depth(pages[parent]) : 0;
        var depths = pages.Values.Select(Depth).ToList();
        await Assert.That(depths.Max()).IsGreaterThanOrEqualTo(4);
        await Assert.That(depths.Max()).IsLessThan(SampleDataGenerator.MaxPageDepth);
        await Assert.That(pages.Values.Count(page => page.ParentId is null)).IsGreaterThan(5);

        // Some pages are about an area, and some are not; every area they name exists.
        var inAreas = pages.Values.Where(page => page.AreaId is not null).ToList();
        await Assert.That(inAreas.Count).IsBetween(50, 250);
        await Assert.That(inAreas.All(page => areaIds.Contains(page.AreaId!.Value))).IsTrue();

        // A page made inside another starts in the same area, so many nested pages share their parent's.
        var nested = pages.Values.Where(page => page.ParentId is not null && pages[page.ParentId.Value].AreaId is not null).ToList();
        await Assert.That(nested.Count(page => page.AreaId == pages[page.ParentId!.Value].AreaId)).IsGreaterThan(nested.Count / 2);

        // Every page has the content of its type's template, as one made in the app does.
        await Assert.That(await context.PageContents.IgnoreQueryFilters().CountAsync()).IsGreaterThan(0);
    }

    [Test]
    public async Task The_same_seed_gives_the_same_pages()
    {
        using var first = new TemporaryDirectory();
        using var second = new TemporaryDirectory();

        await SampleData.FillAsync(new SampleOptions(first.Path, 10, 3, Pages: 80), _now, _london);
        await SampleData.FillAsync(new SampleOptions(second.Path, 10, 3, Pages: 80), _now, _london);

        await Assert.That(await first.DescribePagesAsync()).IsEquivalentTo(await second.DescribePagesAsync(), CollectionOrdering.Matching);
    }

    [Test]
    public async Task Refuses_a_database_that_already_holds_pages()
    {
        using var directory = new TemporaryDirectory();
        await SampleData.FillAsync(new SampleOptions(directory.Path, 1, 1, Pages: 5), _now, _london);

        await Assert.That(() => SampleData.FillAsync(new SampleOptions(directory.Path, 1, 1, Pages: 5), _now, _london))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Reads_the_pages_option_and_keeps_it_in_range()
    {
        await Assert.That(SampleOptions.Parse(["--data", "d"]).Pages).IsEqualTo(0);
        await Assert.That(SampleOptions.Parse(["--data", "d", "--pages", "250"]).Pages).IsEqualTo(250);
        await Assert.That(() => SampleOptions.Parse(["--data", "d", "--pages", "-1"])).Throws<ArgumentException>();
        await Assert.That(() => SampleOptions.Parse(["--data", "d", "--pages", "10001"])).Throws<ArgumentException>();
        await Assert.That(() => SampleOptions.Parse(["--data", "d", "--pages", "many"])).Throws<ArgumentException>();
    }

    [Test]
    public async Task Refuses_a_database_that_already_holds_data()
    {
        using var directory = new TemporaryDirectory();
        await SampleData.FillAsync(new SampleOptions(directory.Path, 20, 1), _now, _london);

        await Assert.That(() => SampleData.FillAsync(new SampleOptions(directory.Path, 20, 1), _now, _london))
            .Throws<InvalidOperationException>();

        await using var context = directory.CreateDbContext();
        await Assert.That(await context.Tasks.IgnoreQueryFilters().CountAsync()).IsEqualTo(20);
    }

    /// <summary>A data directory of its own, deleted after the test.</summary>
    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "avysen-tests", Guid.NewGuid().ToString("N"));

        public AvysenDbContext CreateDbContext() => new(
            new DbContextOptionsBuilder<AvysenDbContext>().UseSqlite(DatabaseLocation.InDirectory(Path).ConnectionString).Options,
            TimeProvider.System);

        /// <summary>Each task's title, status, priority, due date and area name, in creation order.</summary>
        public async Task<List<string>> DescribeAsync()
        {
            await using var context = CreateDbContext();
            var areas = await context.Areas.ToDictionaryAsync(area => area.Id, area => area.Name);
            var tasks = await context.Tasks.IgnoreQueryFilters().ToListAsync();
            return [.. tasks
                .OrderBy(task => task.CreatedAt).ThenBy(task => task.Title)
                .Select(task => $"{task.Title}|{task.Status}|{task.Priority}|{task.DueDate}|{(task.AreaId is { } id ? areas[id] : "")}")];
        }

        /// <summary>Each page's title, type and area name and its parent's title, in creation order.</summary>
        public async Task<List<string>> DescribePagesAsync()
        {
            await using var context = CreateDbContext();
            var areas = await context.Areas.ToDictionaryAsync(area => area.Id, area => area.Name);
            var pages = await context.Pages.IgnoreQueryFilters().ToListAsync();
            var titles = pages.ToDictionary(page => page.Id, page => page.Title);
            return [.. pages
                .OrderBy(page => page.CreatedAt).ThenBy(page => page.Title)
                .Select(page => $"{page.Title}|{page.DocumentType}|{(page.AreaId is { } id ? areas[id] : "")}|{(page.ParentId is { } parent ? titles[parent] : "")}")];
        }

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
