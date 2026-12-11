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
/// <param name="AttachmentsLeftOut">Whether it was taken without attachments, by the user's choice.</param>
public sealed record Backup(string Path, DateTimeOffset CreatedAt, BackupKind Kind, long Size, bool AttachmentsLeftOut = false);

/// <summary>A backup just taken, and how many attachments couldn't go in it because their files are missing or damaged.</summary>
public sealed record TakenBackup(Backup Backup, int MissingAttachments = 0);

/// <summary>
/// A finished backup, and what went wrong, if anything did: attachments whose files are missing or damaged,
/// copying it to the second folder, or removing old daily backups. The words can be shown as they are.
/// </summary>
public sealed record BackupResult(Backup Backup, string? Problem);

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
