namespace Avysen.Core.Backups;

/// <summary>Why a backup was taken. Only <see cref="Daily"/> backups are pruned automatically.</summary>
public enum BackupKind
{
    Daily,
    Manual,
    BeforeMigration,
    BeforeRestore,
}

/// <summary>A backup archive on disk.</summary>
/// <param name="Path">The archive's full path.</param>
/// <param name="CreatedAt">When it was taken, to the second, in UTC.</param>
/// <param name="Kind">Why it was taken.</param>
/// <param name="Size">The archive's size in bytes.</param>
public sealed record Backup(string Path, DateTimeOffset CreatedAt, BackupKind Kind, long Size);

/// <summary>A finished backup, and what went wrong copying it to the second folder, if anything did.</summary>
public sealed record BackupResult(Backup Backup, string? SecondCopyProblem);

/// <summary>A backup could not be taken, copied or read. The message says why, in words the UI can show.</summary>
public sealed class BackupException : Exception
{
    public BackupException(string message)
        : base(message)
    {
    }

    public BackupException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
