using System.Data.Common;
using Avysen.Core.Areas;
using Avysen.Core.Captures;
using Avysen.Core.Pages;
using Avysen.Core.Tasks;
using Avysen.Core.Time;
using Avysen.Data.Areas;
using Avysen.Data.Backups;
using Avysen.Data.Captures;
using Avysen.Data.Database;
using Avysen.Data.Pages;
using Avysen.Data.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace Avysen.SampleData;

/// <summary>Creates or upgrades the database in a data directory, then fills it with synthetic data.</summary>
internal static class SampleData
{
    /// <exception cref="InvalidOperationException">The database already holds areas, tasks, captures or pages; nothing was written.</exception>
    public static async Task<SampleSummary> FillAsync(SampleOptions options, DateTimeOffset now, TimeZoneInfo zone, CancellationToken cancellationToken = default)
    {
        var clock = new SampleClock(now - SampleDataGenerator.History, zone);
        var location = DatabaseLocation.InDirectory(options.DataDirectory);
        var contexts = new ContextFactory(location, clock);

        var backups = new BackupStore(location, clock, new BackupStoreOptions("sample-data"), NullLogger<BackupStore>.Instance);
        await new DatabaseMigrator(location, contexts, backups, NullLogger<DatabaseMigrator>.Instance).MigrateAsync(cancellationToken);

        await using (var context = contexts.CreateDbContext())
        {
            if (await context.Areas.IgnoreQueryFilters().AnyAsync(cancellationToken)
                || await context.Tasks.IgnoreQueryFilters().AnyAsync(cancellationToken)
                || await context.Captures.IgnoreQueryFilters().AnyAsync(cancellationToken)
                || await context.Pages.IgnoreQueryFilters().AnyAsync(cancellationToken))
            {
                throw new InvalidOperationException(
                    $"The database in {options.DataDirectory} already holds areas, tasks, captures or pages. Choose an empty or new data directory.");
            }
        }

        var areaStore = new AreaStore(contexts);
        var userClock = new UserClock(clock);
        var tasks = new TaskService(new TaskStore(contexts), areaStore, userClock);
        var pages = new PageService(new PageStore(contexts), areaStore, clock);
        var generator = new SampleDataGenerator(
            new AreaService(areaStore, clock),
            tasks,
            new CaptureService(new CaptureStore(contexts), tasks, pages, userClock),
            pages,
            clock,
            new Random(options.Seed));
        return await generator.GenerateAsync(options.Tasks, options.Pages, now, cancellationToken);
    }

    private sealed class ContextFactory(DatabaseLocation location, TimeProvider clock) : IDbContextFactory<AvysenDbContext>
    {
        private readonly DbContextOptions<AvysenDbContext> _options = new DbContextOptionsBuilder<AvysenDbContext>()
            .UseSqlite(location.ConnectionString)
            .AddInterceptors(new FewerDiskSyncs())
            .Options;

        public AvysenDbContext CreateDbContext() => new(_options, clock);
    }

    /// <summary>
    /// Waits for the disk only at checkpoints, not after every one-task transaction, which makes the
    /// full dataset many times faster to write. A sudden power cut could lose the last few tasks,
    /// which doesn't matter for generated data. The app itself keeps SQLite's default.
    /// </summary>
    private sealed class FewerDiskSyncs : DbConnectionInterceptor
    {
        public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA synchronous = NORMAL;";
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA synchronous = NORMAL;";
            command.ExecuteNonQuery();
        }
    }
}
