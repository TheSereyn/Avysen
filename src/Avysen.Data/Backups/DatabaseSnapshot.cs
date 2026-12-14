using Microsoft.Data.Sqlite;

namespace Avysen.Data.Backups;

/// <summary>A consistent copy of the database in a file of its own, checked and described for a manifest.</summary>
internal static class DatabaseSnapshot
{
    private const string MigrationsTable = "__EFMigrationsHistory";

    /// <summary>
    /// Copies the database with SQLite's online backup API, which includes anything still in the
    /// write-ahead log, then checks the copy's integrity.
    /// </summary>
    public static async Task TakeAsync(string connectionString, string destinationPath, CancellationToken cancellationToken)
    {
        await using (var source = new SqliteConnection(connectionString))
        await using (var destination = Open(destinationPath))
        {
            await source.OpenAsync(cancellationToken);
            await destination.OpenAsync(cancellationToken);
            source.BackupDatabase(destination);

            // The backup API copies the live database's write-ahead log mode into the copy. Every later connection
            // would then create -wal and -shm files beside it, and a read-only one can't remove them. A copy that
            // is only read, then zipped, is better in the rollback journal mode, which uses no extra files.
            await using var command = destination.CreateCommand();
            command.CommandText = "PRAGMA journal_mode = DELETE";
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await CheckIntegrityAsync(destinationPath, cancellationToken);
    }

    /// <exception cref="InvalidDataException">The file isn't a sound SQLite database.</exception>
    public static async Task CheckIntegrityAsync(string databasePath, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(databasePath, cancellationToken);
        var result = await ScalarAsync(connection, "PRAGMA integrity_check", cancellationToken);
        if (!string.Equals(result, "ok", StringComparison.Ordinal))
        {
            throw new InvalidDataException("The database copy failed its integrity check.");
        }
    }

    /// <summary>Rows that refer to a missing row, which a restored database must not have.</summary>
    /// <exception cref="InvalidDataException">Some row refers to a row that isn't there.</exception>
    public static async Task CheckReferencesAsync(string databasePath, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(databasePath, cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_key_check";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidDataException("The database has rows that refer to missing rows.");
        }
    }

    /// <summary>The number of rows in each table, by table name, leaving out SQLite's and EF Core's own tables.</summary>
    public static async Task<SortedDictionary<string, long>> CountRecordsAsync(string databasePath, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(databasePath, cancellationToken);

        var tables = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name <> $migrations ORDER BY name";
            command.Parameters.AddWithValue("$migrations", MigrationsTable);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                tables.Add(reader.GetString(0));
            }
        }

        var counts = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var table in tables)
        {
            var count = await ScalarAsync(connection, $"SELECT COUNT(*) FROM \"{table.Replace("\"", "\"\"", StringComparison.Ordinal)}\"", cancellationToken);
            counts[table] = long.Parse(count!, System.Globalization.CultureInfo.InvariantCulture);
        }

        return counts;
    }

    /// <summary>
    /// The SHA-256 of every attachment the database records, each once; none for a database from before attachments.
    /// </summary>
    public static async Task<IReadOnlyList<string>> AttachmentHashesAsync(string databasePath, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(databasePath, cancellationToken);
        if (await ScalarAsync(connection, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Attachments'", cancellationToken) == "0")
        {
            return [];
        }

        var hashes = new List<string>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT DISTINCT Hash FROM Attachments ORDER BY Hash";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            hashes.Add(reader.GetString(0));
        }

        return hashes;
    }

    /// <summary>The last migration applied to the database, or null if EF Core never migrated it.</summary>
    public static async Task<string?> SchemaVersionAsync(string databasePath, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(databasePath, cancellationToken);
        var exists = await ScalarAsync(connection, $"SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '{MigrationsTable}'", cancellationToken);
        return exists == "0"
            ? null
            : await ScalarAsync(connection, $"SELECT MigrationId FROM \"{MigrationsTable}\" ORDER BY MigrationId DESC LIMIT 1", cancellationToken);
    }

    /// <summary>Whether a database has any trigger or view, whatever its name. Avysen's has none.</summary>
    public static async Task<bool> HasTriggersOrViewsAsync(string databasePath, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(databasePath, cancellationToken);
        return await ScalarAsync(connection, "SELECT COUNT(*) FROM sqlite_schema WHERE type IN ('trigger', 'view')", cancellationToken) != "0";
    }

    /// <summary>
    /// Every column of every table in a database, as SQLite reads the schema, so how its SQL is written makes no
    /// difference. SQLite's own tables, such as <c>sqlite_stat1</c> that <c>PRAGMA optimize</c> can add, are left out.
    /// </summary>
    public static async Task<IReadOnlySet<SchemaColumn>> ReadColumnsAsync(string databasePath, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(databasePath, cancellationToken);
        return await ReadColumnsAsync(connection, cancellationToken);
    }

    /// <inheritdoc cref="ReadColumnsAsync(string, CancellationToken)"/>
    public static async Task<IReadOnlySet<SchemaColumn>> ReadColumnsAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        // table_xinfo, unlike table_info, lists generated columns too.
        command.CommandText = """
            SELECT t.name, t.type, c.name, upper(c.type), c."notnull", c.pk, c.hidden
            FROM pragma_table_list AS t JOIN pragma_table_xinfo(t.name) AS c
            WHERE t.schema = 'main' AND t.name NOT LIKE 'sqlite\_%' ESCAPE '\'
            """;
        var columns = new HashSet<SchemaColumn>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            columns.Add(new SchemaColumn(
                reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetBoolean(4), reader.GetInt32(5), reader.GetInt32(6)));
        }

        return columns;
    }

    /// <summary>Opens a database read-only, with its schema untrusted.</summary>
    private static async Task<SqliteConnection> OpenAsync(string path, CancellationToken cancellationToken)
    {
        var connection = Open(path, readOnly: true);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = Database.UntrustedSchema.Pragma;
            await command.ExecuteNonQueryAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static SqliteConnection Open(string path, bool readOnly = false) =>
        new(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString());

    private static async Task<string?> ScalarAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return value is null or DBNull ? null : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>One column of one table, as SQLite describes it.</summary>
/// <param name="Table"></param>
/// <param name="TableKind">An ordinary table, or a virtual one, which Avysen doesn't make.</param>
/// <param name="Name"></param>
/// <param name="Type"></param>
/// <param name="NotNull"></param>
/// <param name="PrimaryKey">Its place in the table's primary key, from 1, or 0 if it isn't in it.</param>
/// <param name="Hidden">0 for an ordinary column; anything else is generated or hidden.</param>
internal sealed record SchemaColumn(string Table, string TableKind, string Name, string Type, bool NotNull, int PrimaryKey, int Hidden);
