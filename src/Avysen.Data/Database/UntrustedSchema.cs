using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Avysen.Data.Database;

/// <summary>
/// Turns SQLite's <c>trusted_schema</c> off on every connection, so triggers and views in the
/// database file can't call functions that have side effects. A restored database is a file the
/// user chose, so its schema is never trusted, even after it has been checked.
/// </summary>
internal sealed class UntrustedSchema : DbConnectionInterceptor
{
    public const string Pragma = "PRAGMA trusted_schema=OFF;";

    public static UntrustedSchema Instance { get; } = new();

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = connection.CreateCommand();
        command.CommandText = Pragma;
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = Pragma;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
