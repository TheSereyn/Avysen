using System.Data.Common;
using Avysen.Core.Areas;
using Avysen.Core.Captures;
using Avysen.Core.Pages;
using Avysen.Core.Records;
using Avysen.Core.Tasks;
using Avysen.Core.Time;
using Avysen.Data.Areas;
using Avysen.Data.Captures;
using Avysen.Data.Database;
using Avysen.Data.Pages;
using Avysen.Data.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Avysen.Data.Tests.Captures;

public class CaptureStoreTests
{
    [Test]
    public async Task Adds_a_capture_and_reads_every_field_back()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new CaptureStore(database);
        var capture = new Capture { Text = "Ring the garage\nabout the MOT", Link = "https://example.com/mot" };

        await store.AddAsync(capture);

        var stored = await store.FindAsync(capture.Id);
        await Assert.That(stored!.Text).IsEqualTo("Ring the garage\nabout the MOT");
        await Assert.That(stored.Link).IsEqualTo("https://example.com/mot");
        await Assert.That(stored.State).IsEqualTo(CaptureState.New);
        await Assert.That(stored.ProcessedAt).IsNull();
    }

    [Test]
    public async Task States_are_stored_as_their_fixed_numbers()
    {
        using var database = await MigratedDatabaseAsync();
        await new CaptureStore(database).AddAsync(new Capture { Text = "T", State = CaptureState.Discarded });

        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT State FROM Captures").Single()).IsEqualTo("2");
    }

    [Test]
    public async Task The_inbox_lists_only_new_captures_oldest_first()
    {
        using var database = await MigratedDatabaseAsync();
        var store = new CaptureStore(database);
        foreach (var (text, state) in new[] { ("First", CaptureState.New), ("Processed", CaptureState.Processed), ("Second", CaptureState.New), ("Discarded", CaptureState.Discarded) })
        {
            await store.AddAsync(new Capture { Text = text, State = state });
            database.Time.Advance(TimeSpan.FromMinutes(1));
        }

        await Assert.That((await store.ListNewAsync()).Select(capture => capture.Text)).IsEquivalentTo(["First", "Second"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Processing_writes_the_task_its_activity_the_capture_state_and_the_output_together()
    {
        using var database = await MigratedDatabaseAsync();
        var (captures, service) = Services(database);
        var area = new Area { Name = "Home" };
        await new AreaStore(database).AddAsync(area);
        var capture = await service.CaptureAsync("Ring the garage about the MOT");
        database.Time.Advance(TimeSpan.FromHours(2));

        var task = await service.ProcessIntoTaskAsync(capture, Details("Book the MOT", area.Id));

        var stored = await new TaskStore(database).FindAsync(task.Id);
        await Assert.That(stored!.Title).IsEqualTo("Book the MOT");
        await Assert.That(stored.AreaId).IsEqualTo(area.Id);
        await Assert.That(stored.DueDate).IsEqualTo(new DateOnly(2026, 12, 10));
        await Assert.That((await new TaskStore(database).ListActivityAsync(task.Id)).Single().Kind).IsEqualTo(TaskActivityKind.Created);
        var processed = await captures.FindAsync(capture.Id);
        await Assert.That(processed!.State).IsEqualTo(CaptureState.Processed);
        await Assert.That(processed.ProcessedAt).IsEqualTo(database.Time.GetUtcNow());
        await Assert.That(processed.Text).IsEqualTo("Ring the garage about the MOT");
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Kind || ',' || RecordId FROM CaptureOutputs").Single())
            .IsEqualTo($"0,{task.Id.ToString().ToUpperInvariant()}");
        await Assert.That((await service.FindOriginAsync(task))!.Id).IsEqualTo(capture.Id);
        await Assert.That(await captures.ListNewAsync()).IsEmpty();
    }

    [Test]
    public async Task A_failure_part_way_through_processing_leaves_nothing_half_written()
    {
        using var database = await MigratedDatabaseAsync();
        var capture = await Services(database).Service.CaptureAsync("Ring the garage about the MOT");

        // The last row written, the link from the capture to its task, fails.
        var failing = new FailingContextFactory(database, "INSERT INTO \"CaptureOutputs\"");
        var (_, service) = Services(failing);
        await Assert.That(() => service.ProcessIntoTaskAsync(capture, Details("Book the MOT", null))).Throws<DbUpdateException>();

        await Assert.That(failing.Failures).IsEqualTo(1);
        foreach (var table in new[] { "Tasks", "TaskActivity", "CaptureOutputs" })
        {
            await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, $"SELECT COUNT(*) FROM {table}").Single()).IsEqualTo("0");
        }

        var stored = await new CaptureStore(database).FindAsync(capture.Id);
        await Assert.That(stored!.State).IsEqualTo(CaptureState.New);
        await Assert.That(stored.Revision).IsEqualTo(1);
        await Assert.That(capture.State).IsEqualTo(CaptureState.New);

        // Nothing is left over to get in the way of trying again.
        var task = await Services(database).Service.ProcessIntoTaskAsync(capture, Details("Book the MOT", null));
        await Assert.That(await new TaskStore(database).FindAsync(task.Id)).IsNotNull();
    }

    [Test]
    public async Task Processing_into_a_page_writes_the_page_its_content_the_capture_state_and_the_output_together()
    {
        using var database = await MigratedDatabaseAsync();
        var (captures, service) = Services(database);
        var area = new Area { Name = "Home" };
        await new AreaStore(database).AddAsync(area);
        var capture = await service.CaptureAsync("Fence repair\nPosts are rotten.", "https://example.com/fencing");
        database.Time.Advance(TimeSpan.FromHours(2));

        var page = await service.ProcessIntoPageAsync(capture, "Fence repair", area.Id);

        var pages = new PageService(new PageStore(database), new AreaStore(database), database.Time);
        var stored = (await pages.FindAsync(page.Id))!;
        await Assert.That(stored.Title).IsEqualTo("Fence repair");
        await Assert.That((await pages.ListAreasAsync(stored)).Select(pageArea => (pageArea.Area.Id, pageArea.State))).IsEquivalentTo([(area.Id, AreaPageState.Added)]);
        var content = await pages.GetContentAsync(stored);
        await Assert.That(content.Json).Contains("\"text\":\"Posts are rotten.\"");
        await Assert.That(content.Json).Contains("\"href\":\"https://example.com/fencing\"");
        var processed = (await captures.FindAsync(capture.Id))!;
        await Assert.That((processed.State, processed.ProcessedAt)).IsEqualTo((CaptureState.Processed, (DateTimeOffset?)database.Time.GetUtcNow()));
        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT Kind || ',' || RecordId FROM CaptureOutputs").Single())
            .IsEqualTo($"1,{page.Id.ToString().ToUpperInvariant()}");
        await Assert.That((await service.FindOriginAsync(stored))!.Id).IsEqualTo(capture.Id);
    }

    [Test]
    public async Task A_failure_part_way_through_processing_into_a_page_leaves_nothing_half_written()
    {
        using var database = await MigratedDatabaseAsync();
        var area = new Area { Name = "Home" };
        await new AreaStore(database).AddAsync(area);
        var capture = await Services(database).Service.CaptureAsync("Fence repair\nPosts are rotten.");

        // The link from the capture to its page, written after the page, its content and its Area entry, fails.
        var failing = new FailingContextFactory(database, "INSERT INTO \"CaptureOutputs\"");
        var (_, service) = Services(failing);
        await Assert.That(() => service.ProcessIntoPageAsync(capture, "Fence repair", area.Id)).Throws<DbUpdateException>();

        await Assert.That(failing.Failures).IsEqualTo(1);
        foreach (var table in new[] { "Pages", "PageContents", "AreaPages", "CaptureOutputs" })
        {
            await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, $"SELECT COUNT(*) FROM {table}").Single()).IsEqualTo("0");
        }

        var stored = (await new CaptureStore(database).FindAsync(capture.Id))!;
        await Assert.That((stored.State, stored.Revision)).IsEqualTo((CaptureState.New, 1));
        await Assert.That(capture.State).IsEqualTo(CaptureState.New);

        // Nothing is left over to get in the way of trying again.
        var page = await Services(database).Service.ProcessIntoPageAsync(capture, "Fence repair", area.Id);
        await Assert.That(await new PageStore(database).FindAsync(page.Id)).IsNotNull();
    }

    [Test]
    public async Task Processing_a_capture_changed_elsewhere_saves_nothing()
    {
        using var database = await MigratedDatabaseAsync();
        var (captures, service) = Services(database);
        var capture = await service.CaptureAsync("Ring the garage");
        var elsewhere = (await captures.FindAsync(capture.Id))!;
        await service.DiscardAsync(elsewhere);
        await service.RestoreAsync(elsewhere);

        await Assert.That(() => service.ProcessIntoTaskAsync(capture, Details("Book the MOT", null))).Throws<RecordConflictException>();

        await Assert.That(TemporaryDatabase.Query(database.Location.DatabasePath, "SELECT COUNT(*) FROM Tasks").Single()).IsEqualTo("0");
        await Assert.That(capture.State).IsEqualTo(CaptureState.New);
    }

    [Test]
    public async Task Discarding_and_restoring_change_only_the_state()
    {
        using var database = await MigratedDatabaseAsync();
        var (captures, service) = Services(database);
        var capture = await service.CaptureAsync("Maybe learn the ukulele");

        await service.DiscardAsync(capture);
        await Assert.That((await captures.FindAsync(capture.Id))!.State).IsEqualTo(CaptureState.Discarded);
        await Assert.That(await captures.ListNewAsync()).IsEmpty();

        await service.RestoreAsync(capture);
        await Assert.That((await captures.ListNewAsync()).Single().Text).IsEqualTo("Maybe learn the ukulele");
    }

    [Test]
    public async Task A_task_made_another_way_has_no_origin()
    {
        using var database = await MigratedDatabaseAsync();
        var task = new WorkTask { Title = "T" };
        await new TaskStore(database).AddAsync(task, []);

        await Assert.That(await new CaptureStore(database).FindOriginAsync(task.Id)).IsNull();
    }

    private static TaskDetails Details(string title, Guid? areaId) =>
        new(title, "", WorkTaskStatus.ToDo, Priority.None, new DateOnly(2026, 12, 10), null, areaId);

    private static (CaptureStore Store, CaptureService Service) Services(IDbContextFactory<AvysenDbContext> contexts)
    {
        var time = contexts is TemporaryDatabase database ? database.Time : ((FailingContextFactory)contexts).Database.Time;
        var store = new CaptureStore(contexts);
        var clock = new UserClock(time);
        var tasks = new TaskService(new TaskStore(contexts), new AreaStore(contexts), clock);
        var pages = new PageService(new PageStore(contexts), new AreaStore(contexts), time);
        return (store, new CaptureService(store, tasks, pages, clock));
    }

    private static async Task<TemporaryDatabase> MigratedDatabaseAsync()
    {
        var database = new TemporaryDatabase();
        await database.CreateMigrator().MigrateAsync();
        return database;
    }

    /// <summary>Contexts on the same database whose SQL fails when it starts with the given text.</summary>
    private sealed class FailingContextFactory(TemporaryDatabase database, string failingSql) : IDbContextFactory<AvysenDbContext>
    {
        private readonly FailingCommands _interceptor = new(failingSql);

        public TemporaryDatabase Database => database;

        public int Failures => _interceptor.Failures;

        public AvysenDbContext CreateDbContext() => new(
            new DbContextOptionsBuilder<AvysenDbContext>().UseSqlite(database.Location.ConnectionString).AddInterceptors(_interceptor).Options,
            database.Time);
    }

    private sealed class FailingCommands(string failingSql) : DbCommandInterceptor
    {
        public int Failures { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains(failingSql, StringComparison.Ordinal))
            {
                Failures++;
                throw new InvalidOperationException("Injected failure.");
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
