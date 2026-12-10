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

    /// <summary>
    /// The tables, indexes, triggers and views in a database, with the SQL that made them, sorted by
    /// type and name. SQLite's own tables and indexes, such as <c>sqlite_stat1</c> that
    /// <c>PRAGMA optimize</c> can add, are left out; a trigger or view with such a name is not. Line
    /// endings in the SQL are normalised.
    /// </summary>
    public static async Task<IReadOnlyList<SchemaObject>> ReadSchemaAsync(string databasePath, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(databasePath, cancellationToken);
        return await ReadSchemaAsync(connection, cancellationToken);
    }

    /// <inheritdoc cref="ReadSchemaAsync(string, CancellationToken)"/>
    public static async Task<IReadOnlyList<SchemaObject>> ReadSchemaAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT type, name, tbl_name, sql FROM sqlite_schema
            WHERE NOT (type IN ('table', 'index') AND name LIKE 'sqlite\_%' ESCAPE '\')
            ORDER BY type, name
            """;
        var objects = new List<SchemaObject>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            objects.Add(new SchemaObject(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                // EF Core writes migration SQL with the line endings of the platform that ran it, so a
                // database migrated on Windows has the same schema as one migrated on Linux.
                reader.IsDBNull(3) ? null : reader.GetString(3).ReplaceLineEndings("\n")));
        }

        return objects;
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

/// <summary>One table, index, trigger or view, as <c>sqlite_schema</c> lists it.</summary>
internal sealed record SchemaObject(string Type, string Name, string Table, string? Sql);
