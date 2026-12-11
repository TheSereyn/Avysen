using Avysen.Data.Attachments;
using Avysen.Data.Database;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Avysen.Data.Backups;

/// <summary>
/// Swaps a staged restore in at start-up, before anything opens the database (decision 0016).
/// <see cref="RestoreStore"/> unpacks and checks the backup in <c>restore/</c> and writes the ready
/// marker last, so only a copy that passed every check is ever swapped in.
/// </summary>
public sealed partial class PendingRestore(DatabaseLocation location, ILogger<PendingRestore> logger)
{
    public const string FolderName = "restore";

    public const string ReadyMarker = "ready";

    /// <summary>Where the attachments being replaced go, in the staging folder, to be removed with it.</summary>
    public const string PreviousAttachments = "previous-attachments";

    public static string StagingFolder(DatabaseLocation location) =>
        Path.Combine(Path.GetDirectoryName(location.DatabasePath)!, FolderName);

    /// <summary>Swaps in a staged restore if one is ready. Returns whether it did.</summary>
    public bool Apply()
    {
        var staging = StagingFolder(location);
        if (!Directory.Exists(staging))
        {
            return false;
        }

        var staged = Path.Combine(staging, BackupArchive.DatabaseEntry);
        if (!File.Exists(Path.Combine(staging, ReadyMarker)) || !File.Exists(staged))
        {
            // Left by a restore that stopped part-way, or one already swapped in: nothing to do.
            Discard(location);
            LogDiscarded();
            return false;
        }

        using (var connection = new SqliteConnection(location.ConnectionString))
        {
            SqliteConnection.ClearPool(connection);
        }

        // The write-ahead log files belong to the database being replaced, and SQLite would apply
        // them to the restored one, so they go first. The data in them is in the backup taken before
        // restoring.
        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            File.Delete(location.DatabasePath + suffix);
        }

        SwapAttachments(staging);
        File.Move(staged, location.DatabasePath, overwrite: true);
        Discard(location);
        LogApplied();
        return true;
    }

    /// <summary>
    /// Puts the staged attachments in place of those there now, which go with the staging folder. Each step is a
    /// rename on one disk, and one that is interrupted is finished at the next start: once the staged folder has
    /// moved, this does nothing more, so it never moves the restored attachments away. A backup taken without
    /// attachments stages no folder, and those there now stay.
    /// </summary>
    private void SwapAttachments(string staging)
    {
        var stagedAttachments = Path.Combine(staging, BackupArchive.AttachmentsFolder);
        if (!Directory.Exists(stagedAttachments))
        {
            return;
        }

        var live = AttachmentFolder.InDirectory(Path.GetDirectoryName(location.DatabasePath)!).Path;
        if (Directory.Exists(live))
        {
            var previous = Path.Combine(staging, PreviousAttachments);
            if (Directory.Exists(previous))
            {
                Directory.Delete(previous, recursive: true);
            }

            Directory.Move(live, previous);
        }

        Directory.Move(stagedAttachments, live);
        LogAttachmentsSwapped();
    }

    /// <summary>Removes anything staged, ready or not.</summary>
    public static void Discard(DatabaseLocation location)
    {
        var staging = StagingFolder(location);
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Restored the database from the backup chosen before restarting.")]
    private partial void LogApplied();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Restored the attachments from the backup chosen before restarting.")]
    private partial void LogAttachmentsSwapped();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Removed an unfinished restore.")]
    private partial void LogDiscarded();
}
