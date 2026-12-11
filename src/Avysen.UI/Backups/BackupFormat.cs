using System.Globalization;
using Avysen.Core.Backups;

namespace Avysen.UI.Backups;

/// <summary>How backups read on screen.</summary>
public static class BackupFormat
{
    public static string Kind(BackupKind kind) => kind switch
    {
        BackupKind.Daily => "Daily",
        BackupKind.Manual => "Backed up by you",
        BackupKind.BeforeMigration => "Before an upgrade",
        BackupKind.BeforeRestore => "Before a restore",
        _ => kind.ToString(),
    };

    /// <summary>"Daily", or "Daily, without attachments".</summary>
    public static string Kind(Backup backup) => Kind(backup.Kind) + (backup.AttachmentsLeftOut ? ", without attachments" : "");

    /// <summary>"820 KB" or "1.4 MB", in the culture's number format.</summary>
    public static string Size(long bytes) => bytes switch
    {
        < 1024 * 1024 => $"{Math.Max(1, (bytes + 1023) / 1024).ToString(CultureInfo.CurrentCulture)} KB",
        < 1024L * 1024 * 1024 => $"{(bytes / (1024.0 * 1024)).ToString("0.0", CultureInfo.CurrentCulture)} MB",
        _ => $"{(bytes / (1024.0 * 1024 * 1024)).ToString("0.0", CultureInfo.CurrentCulture)} GB",
    };
}
