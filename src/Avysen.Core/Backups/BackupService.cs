using System.Globalization;
using Avysen.Core.Records;
using Avysen.Core.Settings;
using Avysen.Core.Time;

namespace Avysen.Core.Backups;

/// <summary>
/// Takes backups and keeps them in order (decision 0016): copies each to the second folder if one is
/// set, prunes old daily backups once a new one is safely written, and works out when the next daily
/// backup is due. One backup runs at a time.
/// </summary>
public sealed class BackupService(IBackupStore store, SettingsService settings, UserClock clock) : IDisposable
{
    public const int MinimumKept = 1;
    public const int MaximumKept = 100;

    public static readonly SettingKey<string> TimeSetting = new("backup.time", "12:00");
    public static readonly SettingKey<int> KeepSetting = new("backup.keep", 10);
    public static readonly SettingKey<string?> SecondFolderSetting = new("backup.secondFolder", null);

    public static readonly SettingKey<bool> IncludeAttachmentsSetting = new("backup.includeAttachments", true);

    public static readonly TimeOnly DefaultTime = new(12, 0);

    private readonly SemaphoreSlim _running = new(1, 1);

    /// <summary>Raised after a backup is taken, or the backup settings change.</summary>
    public event Func<Task>? Changed;

    public string Folder => store.Folder;

    public async Task<BackupSettings> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        var time = TimeOnly.TryParseExact(await settings.GetAsync(TimeSetting, cancellationToken), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : DefaultTime;
        var keep = Math.Clamp(await settings.GetAsync(KeepSetting, cancellationToken), MinimumKept, MaximumKept);
        var secondFolder = await settings.GetAsync(SecondFolderSetting, cancellationToken);
        return new BackupSettings(time, keep, string.IsNullOrWhiteSpace(secondFolder) ? null : secondFolder, await settings.GetAsync(IncludeAttachmentsSetting, cancellationToken));
    }

    /// <summary>Sets the local time of day the daily backup runs, to the minute.</summary>
    public async Task SetTimeAsync(TimeOnly time, CancellationToken cancellationToken = default)
    {
        await settings.SetAsync(TimeSetting, time.ToString("HH:mm", CultureInfo.InvariantCulture), cancellationToken);
        await RaiseChangedAsync();
    }

    /// <exception cref="RuleException">The number is outside 1 to 100.</exception>
    public async Task SetKeepAsync(int keep, CancellationToken cancellationToken = default)
    {
        if (keep is < MinimumKept or > MaximumKept)
        {
            throw new RuleException($"Keep from {MinimumKept} to {MaximumKept} daily backups.");
        }

        await settings.SetAsync(KeepSetting, keep, cancellationToken);
        await RaiseChangedAsync();
    }

    /// <summary>Sets the folder each backup is also copied to, or stops copying with null.</summary>
    /// <exception cref="RuleException">The folder isn't a full path to a folder that exists, or is the backup folder itself.</exception>
    public async Task SetSecondFolderAsync(string? folder, CancellationToken cancellationToken = default)
    {
        if (folder is not null)
        {
            if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
            {
                throw new RuleException("Choose a folder that exists.");
            }

            if (SameFolder(folder, store.Folder))
            {
                throw new RuleException("Choose a folder other than the one backups are already kept in.");
            }
        }

        await settings.SetAsync(SecondFolderSetting, folder, cancellationToken);
        await RaiseChangedAsync();
    }

    /// <summary>Sets whether backups include attachments. The one taken before a restore always does.</summary>
    public async Task SetIncludeAttachmentsAsync(bool include, CancellationToken cancellationToken = default)
    {
        await settings.SetAsync(IncludeAttachmentsSetting, include, cancellationToken);
        await RaiseChangedAsync();
    }

    /// <summary>The backups in the data directory's backup folder, newest first.</summary>
    /// <exception cref="BackupException">The folder couldn't be read.</exception>
    public IReadOnlyList<Backup> List() => store.List(store.Folder);

    /// <summary>
    /// Takes a backup, then copies it to the second folder if one is set. A new daily backup then
    /// prunes daily backups beyond the number to keep in each folder; other kinds prune nothing, so
    /// a backup being restored can't be pruned by the backup taken first. An attachment that is missing or
    /// damaged, a failed copy, or an old backup that can't be removed is reported in the result, not thrown.
    /// </summary>
    /// <exception cref="BackupException">The backup could not be taken; nothing was pruned.</exception>
    public async Task<BackupResult> BackUpAsync(BackupKind kind, CancellationToken cancellationToken = default)
    {
        BackupResult result;
        await _running.WaitAsync(cancellationToken);
        try
        {
            var current = await GetSettingsAsync(cancellationToken);
            // A restore can replace attachments, or leave them with no record and so to be removed, and only the
            // backup taken first brings them back.
            var (backup, missing) = await store.CreateAsync(kind, current.IncludeAttachments || kind == BackupKind.BeforeRestore, cancellationToken);
            var prune = kind == BackupKind.Daily;
            List<string> problems = [];
            if (missing > 0)
            {
                problems.Add(missing == 1
                    ? "1 attachment couldn't be backed up, because its file is missing or damaged."
                    : $"{missing} attachments couldn't be backed up, because their files are missing or damaged.");
            }

            if (prune && !Prune(store.Folder, current.Keep))
            {
                problems.Add("Some old backups couldn't be removed. The logs have the details.");
            }

            if (current.SecondFolder is { } secondFolder)
            {
                try
                {
                    if (!Directory.Exists(secondFolder))
                    {
                        throw new BackupException("The second backup folder isn't available.");
                    }

                    await store.CopyAsync(backup, secondFolder, cancellationToken);
                    if (prune && !Prune(secondFolder, current.Keep))
                    {
                        problems.Add("Some old backups couldn't be removed from the second folder. The logs have the details.");
                    }
                }
                catch (BackupException exception)
                {
                    problems.Add(exception.Message);
                }
            }

            result = new BackupResult(backup, problems.Count == 0 ? null : string.Join(" ", problems));
        }
        finally
        {
            _running.Release();
        }

        await RaiseChangedAsync();
        return result;
    }

    /// <summary>When the next daily backup is due, which may already have passed.</summary>
    public async Task<DateTimeOffset> NextDailyAsync(CancellationToken cancellationToken = default)
    {
        var time = (await GetSettingsAsync(cancellationToken)).Time;
        var lastDaily = List().FirstOrDefault(backup => backup.Kind == BackupKind.Daily);
        return DueAfter(lastDaily?.CreatedAt, time, clock.Zone);
    }

    /// <summary>
    /// The first time <paramref name="time"/> occurs in <paramref name="zone"/> after
    /// <paramref name="lastDaily"/>, so a backup missed while Avysen was closed is due at once.
    /// With no daily backup yet, one is due straight away.
    /// </summary>
    public static DateTimeOffset DueAfter(DateTimeOffset? lastDaily, TimeOnly time, TimeZoneInfo zone)
    {
        if (lastDaily is not { } last)
        {
            return DateTimeOffset.MinValue;
        }

        var date = DateOnly.FromDateTime(TimeZoneRules.ToLocal(last, zone).DateTime);
        var due = TimeZoneRules.ToInstant(date, time, zone);
        return due > last ? due : TimeZoneRules.ToInstant(date.AddDays(1), time, zone);
    }

    public void Dispose() => _running.Dispose();

    /// <summary>Deletes daily backups beyond the number to keep. False if any couldn't be deleted, or the folder couldn't be read; the store logs why.</summary>
    private bool Prune(string folder, int keep)
    {
        IEnumerable<Backup> old;
        try
        {
            old = store.List(folder).Where(backup => backup.Kind == BackupKind.Daily).Skip(keep);
        }
        catch (BackupException)
        {
            return false;
        }

        var pruned = true;
        foreach (var backup in old)
        {
            try
            {
                store.Delete(backup);
            }
            catch (BackupException)
            {
                // Keep going: one backup held open by another program doesn't stop the rest going.
                pruned = false;
            }
        }

        return pruned;
    }

    /// <summary>
    /// Tells each handler in turn. A handler that throws doesn't stop the others or fail what
    /// changed: the backup or setting is already saved, and handlers report their own problems.
    /// </summary>
    private async Task RaiseChangedAsync()
    {
        if (Changed is { } changed)
        {
            foreach (var handler in changed.GetInvocationList().Cast<Func<Task>>())
            {
                try
                {
                    await handler();
                }
                catch (Exception)
                {
                    // A listener's failure must not fail a backup that has been taken.
                }
            }
        }
    }

    private static bool SameFolder(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}

/// <summary>The backup settings: the daily time in the user's zone, how many daily backups to keep, the second folder, and whether attachments go in.</summary>
public sealed record BackupSettings(TimeOnly Time, int Keep, string? SecondFolder, bool IncludeAttachments = true);
