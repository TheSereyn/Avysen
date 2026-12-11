using System.Globalization;
using System.Text.RegularExpressions;

namespace Avysen.Core.Backups;

/// <summary>
/// Backup archives are named <c>avysen-backup-&lt;UTC time&gt;-&lt;kind&gt;.zip</c>, such as
/// <c>avysen-backup-20261206T120000Z-daily.zip</c>, so a folder can be listed without opening them
/// (decision 0016). One taken without attachments says so, as in <c>-daily-without-attachments.zip</c>
/// (decision 0024). A second backup in the same second gets a number, such as <c>-daily-2.zip</c>.
/// </summary>
public static partial class BackupNames
{
    public const string Extension = ".zip";

    private const string WithoutAttachments = "-without-attachments";

    private const string TimeFormat = "yyyyMMdd'T'HHmmss'Z'";

    public static string KindName(BackupKind kind) => kind switch
    {
        BackupKind.Daily => "daily",
        BackupKind.Manual => "manual",
        BackupKind.BeforeMigration => "before-migration",
        BackupKind.BeforeRestore => "before-restore",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static bool TryParseKind(string name, out BackupKind kind)
    {
        foreach (var candidate in Enum.GetValues<BackupKind>())
        {
            if (KindName(candidate) == name)
            {
                kind = candidate;
                return true;
            }
        }

        kind = default;
        return false;
    }

    /// <summary>The file name for a backup; <paramref name="number"/> above 1 tells apart backups taken in the same second.</summary>
    public static string FileName(DateTimeOffset createdAt, BackupKind kind, int number = 1, bool attachmentsLeftOut = false) =>
        $"avysen-backup-{createdAt.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture)}-{KindName(kind)}"
        + (attachmentsLeftOut ? WithoutAttachments : "")
        + (number > 1 ? $"-{number.ToString(CultureInfo.InvariantCulture)}" : "")
        + Extension;

    /// <summary>Reads the time, the kind and whether attachments were left out from a backup's file name. Anything else in the folder isn't a backup.</summary>
    public static bool TryParse(string fileName, out DateTimeOffset createdAt, out BackupKind kind, out bool attachmentsLeftOut)
    {
        createdAt = default;
        kind = default;
        var match = NamePattern().Match(fileName);
        attachmentsLeftOut = match.Groups["without"].Success;
        return match.Success
            && DateTimeOffset.TryParseExact(match.Groups["time"].Value, TimeFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out createdAt)
            && TryParseKind(match.Groups["kind"].Value, out kind);
    }

    [GeneratedRegex(@"^avysen-backup-(?<time>\d{8}T\d{6}Z)-(?<kind>[a-z-]+?)(?<without>" + WithoutAttachments + @")?(-\d+)?\.zip$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();
}
