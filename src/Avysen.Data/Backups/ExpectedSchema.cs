using Avysen.Data.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Avysen.Data.Backups;

/// <summary>
/// The schema each migration makes: its tables, indexes, triggers and views with their SQL. A
/// database being restored must match it exactly, so a crafted backup can't bring triggers, views
/// or altered tables in under a valid migration ID. Each schema is built once, by migrating an empty
/// in-memory database, and kept for the life of the host.
/// </summary>
public sealed class ExpectedSchema(TimeProvider timeProvider)
{
    private readonly Dictionary<string, IReadOnlyList<SchemaObject>> _built = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _building = new(1, 1);

    /// <summary>The objects a database migrated to <paramref name="migrationId"/> holds, as <see cref="DatabaseSnapshot.ReadSchemaAsync(string, CancellationToken)"/> lists them.</summary>
    internal async Task<IReadOnlyList<SchemaObject>> ForMigrationAsync(string migrationId, CancellationToken cancellationToken)
    {
        await _building.WaitAsync(cancellationToken);
        try
        {
            if (!_built.TryGetValue(migrationId, out var schema))
            {
                schema = await BuildAsync(migrationId, cancellationToken);
                _built[migrationId] = schema;
            }

            return schema;
        }
        finally
        {
            _building.Release();
        }
    }

    private async Task<IReadOnlyList<SchemaObject>> BuildAsync(string migrationId, CancellationToken cancellationToken)
    {
        // An in-memory database lasts as long as its one connection, which EF Core is given open.
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(cancellationToken);
        var options = new DbContextOptionsBuilder<AvysenDbContext>().UseSqlite(connection).Options;
        await using (var context = new AvysenDbContext(options, timeProvider))
        {
            await context.GetService<IMigrator>().MigrateAsync(migrationId, cancellationToken);
        }

        return await DatabaseSnapshot.ReadSchemaAsync(connection, cancellationToken);
    }
}
