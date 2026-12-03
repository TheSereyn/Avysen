namespace Avysen.Data.Database;

/// <summary>Migrating the database failed. The database was put back as it was before.</summary>
public sealed class DatabaseMigrationException(string message, Exception innerException)
    : Exception(message, innerException);
