using Avysen.Core.Backups;
using Avysen.Core.Records;
using Avysen.Core.Settings;
using Avysen.Core.Tests.Settings;
using Avysen.Core.Time;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Core.Tests.Backups;

public sealed class BackupServiceTests : IDisposable
{
    private static readonly TimeZoneInfo _london = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly MemoryBackupStore _store;
    private readonly BackupService _backups;
    private readonly string _secondFolder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "avysen-tests", Guid.NewGuid().ToString("N"))).FullName;

    public BackupServiceTests()
    {
        _time.SetLocalTimeZone(_london);
        _store = new MemoryBackupStore(_time);
        _backups = new BackupService(_store, new SettingsService(new MemorySettingsStore()), new UserClock(_time));
    }

    public void Dispose()
    {
        _backups.Dispose();
        Directory.Delete(_secondFolder, recursive: true);
    }

    [Test]
    public async Task Has_default_settings()
    {
        var settings = await _backups.GetSettingsAsync();

        await Assert.That(settings).IsEqualTo(new BackupSettings(new TimeOnly(12, 0), 10, null));
    }

    [Test]
    public async Task Saves_settings()
    {
        await _backups.SetTimeAsync(new TimeOnly(21, 45));
        await _backups.SetKeepAsync(3);
        await _backups.SetSecondFolderAsync(_secondFolder);
        await _backups.SetIncludeAttachmentsAsync(false);

        await Assert.That(await _backups.GetSettingsAsync()).IsEqualTo(new BackupSettings(new TimeOnly(21, 45), 3, _secondFolder, IncludeAttachments: false));

        await _backups.SetSecondFolderAsync(null);
        await Assert.That((await _backups.GetSettingsAsync()).SecondFolder).IsNull();
    }

    [Test]
    [Arguments(0)]
    [Arguments(101)]
    public async Task Refuses_a_number_to_keep_out_of_range(int keep)
    {
        await Assert.That(() => _backups.SetKeepAsync(keep)).Throws<RuleException>();
    }

    [Test]
    public async Task Refuses_a_second_folder_that_does_not_exist()
    {
        await Assert.That(() => _backups.SetSecondFolderAsync(Path.Combine(_secondFolder, "missing"))).Throws<RuleException>();
        await Assert.That(() => _backups.SetSecondFolderAsync("relative/folder")).Throws<RuleException>();
    }

    [Test]
    public async Task Refuses_the_backup_folder_as_the_second_folder()
    {
        Directory.CreateDirectory(_store.Folder);

        await Assert.That(() => _backups.SetSecondFolderAsync(_store.Folder + Path.DirectorySeparatorChar)).Throws<RuleException>();
    }

    [Test]
    public async Task Says_when_settings_change_or_a_backup_is_taken()
    {
        var changes = 0;
        _backups.Changed += () =>
        {
            changes++;
            return Task.CompletedTask;
        };

        await _backups.SetTimeAsync(new TimeOnly(8, 0));
        await _backups.BackUpAsync(BackupKind.Manual);

        await Assert.That(changes).IsEqualTo(2);
    }

    [Test]
    public async Task Keeps_only_the_newest_daily_backups()
    {
        await _backups.SetKeepAsync(3);
        var manual = await _backups.BackUpAsync(BackupKind.Manual);
        for (var day = 0; day < 5; day++)
        {
            _time.Advance(TimeSpan.FromDays(1));
            await _backups.BackUpAsync(BackupKind.Daily);
        }

        var left = _backups.List();
        await Assert.That(left.Count(backup => backup.Kind == BackupKind.Daily)).IsEqualTo(3);
        await Assert.That(left.Where(backup => backup.Kind == BackupKind.Daily).Select(backup => backup.CreatedAt))
            .IsEquivalentTo([_time.GetUtcNow(), _time.GetUtcNow().AddDays(-1), _time.GetUtcNow().AddDays(-2)]);
        await Assert.That(left).Contains(manual.Backup);
    }

    [Test]
    public async Task Never_prunes_other_kinds()
    {
        await _backups.SetKeepAsync(1);
        foreach (var kind in new[] { BackupKind.Manual, BackupKind.BeforeMigration, BackupKind.BeforeRestore, BackupKind.Manual })
        {
            _time.Advance(TimeSpan.FromMinutes(1));
            await _backups.BackUpAsync(kind);
        }

        await _backups.BackUpAsync(BackupKind.Daily);

        await Assert.That(_backups.List()).Count().IsEqualTo(5);
    }

    [Test]
    public async Task Only_a_new_daily_backup_prunes()
    {
        for (var day = 0; day < 3; day++)
        {
            _time.Advance(TimeSpan.FromDays(1));
            await _backups.BackUpAsync(BackupKind.Daily);
        }

        // Lowering the number kept doesn't prune until the next daily backup.
        await _backups.SetKeepAsync(1);
        await _backups.BackUpAsync(BackupKind.BeforeRestore);
        await Assert.That(_backups.List().Count(backup => backup.Kind == BackupKind.Daily)).IsEqualTo(3);

        _time.Advance(TimeSpan.FromDays(1));
        await _backups.BackUpAsync(BackupKind.Daily);
        await Assert.That(_backups.List().Count(backup => backup.Kind == BackupKind.Daily)).IsEqualTo(1);
    }

    [Test]
    public async Task Prunes_nothing_when_the_backup_fails()
    {
        await _backups.SetKeepAsync(1);
        await _backups.BackUpAsync(BackupKind.Daily);
        _time.Advance(TimeSpan.FromDays(1));
        await _backups.BackUpAsync(BackupKind.Daily);
        _store.Add(_store.Folder, new Backup(Path.Combine(_store.Folder, "old"), _time.GetUtcNow().AddDays(-10), BackupKind.Daily, 1));
        _store.FailCreates = true;

        await Assert.That(() => _backups.BackUpAsync(BackupKind.Daily)).Throws<BackupException>();

        await Assert.That(_backups.List()).Count().IsEqualTo(2);
    }

    [Test]
    public async Task Copies_to_the_second_folder_and_prunes_there_too()
    {
        await _backups.SetKeepAsync(2);
        await _backups.SetSecondFolderAsync(_secondFolder);
        for (var day = 0; day < 4; day++)
        {
            _time.Advance(TimeSpan.FromDays(1));
            var result = await _backups.BackUpAsync(BackupKind.Daily);
            await Assert.That(result.Problem).IsNull();
        }

        await Assert.That(_store.List(_secondFolder).Select(backup => backup.CreatedAt))
            .IsEquivalentTo(_backups.List().Select(backup => backup.CreatedAt));
        await Assert.That(_store.List(_secondFolder)).Count().IsEqualTo(2);
    }

    [Test]
    [Arguments(BackupKind.Daily, true)]
    [Arguments(BackupKind.Manual, true)]
    [Arguments(BackupKind.BeforeRestore, false)]
    public async Task Leaves_attachments_out_by_choice_except_before_a_restore(BackupKind kind, bool leftOut)
    {
        await _backups.SetSecondFolderAsync(_secondFolder);
        await Assert.That((await _backups.BackUpAsync(kind)).Backup.AttachmentsLeftOut).IsFalse();
        await _backups.SetIncludeAttachmentsAsync(false);
        _time.Advance(TimeSpan.FromMinutes(1));

        var result = await _backups.BackUpAsync(kind);

        await Assert.That(result.Backup.AttachmentsLeftOut).IsEqualTo(leftOut);
        await Assert.That(result.Problem).IsNull();
        await Assert.That(_store.List(_secondFolder)[0].AttachmentsLeftOut).IsEqualTo(leftOut);
    }

    [Test]
    [Arguments(1, "1 attachment couldn't be backed up, because its file is missing or damaged.")]
    [Arguments(2, "2 attachments couldn't be backed up, because their files are missing or damaged.")]
    public async Task Reports_attachments_that_could_not_be_backed_up_without_failing_the_backup(int missing, string problem)
    {
        _store.MissingAttachments = missing;

        await Assert.That((await _backups.BackUpAsync(BackupKind.Manual)).Problem).IsEqualTo(problem);
    }

    [Test]
    public async Task Reports_a_failed_copy_without_failing_the_backup()
    {
        await _backups.SetSecondFolderAsync(_secondFolder);
        _store.FailCopies = true;

        var result = await _backups.BackUpAsync(BackupKind.Manual);

        await Assert.That(result.Problem).IsEqualTo("The backup couldn't be copied to the second folder.");
        await Assert.That(_backups.List()).Contains(result.Backup);
    }

    [Test]
    public async Task Reports_a_second_folder_that_has_gone()
    {
        var gone = Directory.CreateDirectory(Path.Combine(_secondFolder, "drive")).FullName;
        await _backups.SetSecondFolderAsync(gone);
        Directory.Delete(gone);

        var result = await _backups.BackUpAsync(BackupKind.Manual);

        await Assert.That(result.Problem).IsEqualTo("The second backup folder isn't available.");
    }

    [Test]
    public async Task Reports_an_old_backup_it_cannot_remove_without_failing_the_backup()
    {
        await _backups.SetKeepAsync(1);
        var locked = _store.Add(_store.Folder, new Backup(Path.Combine(_store.Folder, "locked"), _time.GetUtcNow().AddDays(-3), BackupKind.Daily, 1));
        var other = _store.Add(_store.Folder, new Backup(Path.Combine(_store.Folder, "other"), _time.GetUtcNow().AddDays(-2), BackupKind.Daily, 1));
        _store.Locked.Add(locked.Path);

        var result = await _backups.BackUpAsync(BackupKind.Daily);

        await Assert.That(result.Problem).IsEqualTo("Some old backups couldn't be removed. The logs have the details.");
        // The rest are still pruned.
        await Assert.That(_backups.List()).IsEquivalentTo([result.Backup, locked]);
        await Assert.That(_backups.List()).DoesNotContain(other);
    }

    [Test]
    public async Task Reports_an_old_backup_it_cannot_remove_from_the_second_folder()
    {
        await _backups.SetKeepAsync(1);
        await _backups.SetSecondFolderAsync(_secondFolder);
        var locked = _store.Add(_secondFolder, new Backup(Path.Combine(_secondFolder, "locked"), _time.GetUtcNow().AddDays(-3), BackupKind.Daily, 1));
        _store.Locked.Add(locked.Path);

        var result = await _backups.BackUpAsync(BackupKind.Daily);

        await Assert.That(result.Problem).IsEqualTo("Some old backups couldn't be removed from the second folder. The logs have the details.");
        await Assert.That(_store.List(_secondFolder)).Count().IsEqualTo(2);
    }

    [Test]
    public async Task Reports_a_folder_it_cannot_read_when_pruning()
    {
        _store.FailLists = true;

        var result = await _backups.BackUpAsync(BackupKind.Daily);

        await Assert.That(result.Problem).IsEqualTo("Some old backups couldn't be removed. The logs have the details.");
    }

    [Test]
    public async Task A_failing_listener_does_not_fail_the_backup_or_stop_the_others()
    {
        var told = 0;
        _backups.Changed += () => throw new InvalidOperationException("A listener failed.");
        _backups.Changed += () =>
        {
            told++;
            return Task.CompletedTask;
        };

        var result = await _backups.BackUpAsync(BackupKind.Manual);

        await Assert.That(result.Problem).IsNull();
        await Assert.That(told).IsEqualTo(1);
    }

    [Test]
    public async Task A_first_daily_backup_is_due_at_once()
    {
        await Assert.That(await _backups.NextDailyAsync()).IsLessThanOrEqualTo(_time.GetUtcNow());
    }

    [Test]
    public async Task Ignores_backups_of_other_kinds_when_working_out_the_next_daily_one()
    {
        _store.Add(_store.Folder, new Backup(Path.Combine(_store.Folder, "manual"), _time.GetUtcNow(), BackupKind.Manual, 1));

        await Assert.That(await _backups.NextDailyAsync()).IsLessThanOrEqualTo(_time.GetUtcNow());
    }

    [Test]
    public async Task The_next_daily_backup_is_at_the_chosen_time_after_the_last()
    {
        await _backups.SetTimeAsync(new TimeOnly(12, 0));
        // 10:00 in London (BST), before the day's time.
        _store.Add(_store.Folder, new Backup(Path.Combine(_store.Folder, "a"), new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero), BackupKind.Daily, 1));

        await Assert.That(await _backups.NextDailyAsync()).IsEqualTo(new DateTimeOffset(2026, 7, 1, 11, 0, 0, TimeSpan.Zero));
    }

    [Test]
    [Arguments("2026-07-01T11:00:00Z", "2026-07-02T11:00:00Z")]
    [Arguments("2026-07-01T15:30:00Z", "2026-07-02T11:00:00Z")]
    [Arguments("2026-06-28T11:00:00Z", "2026-06-29T11:00:00Z")]
    // The clocks go forward on 29 March: noon is 11:00 UTC that day, 12:00 UTC the day before.
    [Arguments("2026-03-28T12:00:00Z", "2026-03-29T11:00:00Z")]
    // They go back on 25 October.
    [Arguments("2026-10-24T11:00:00Z", "2026-10-25T12:00:00Z")]
    public async Task Is_due_at_the_next_occurrence_of_the_time(string last, string due)
    {
        await Assert.That(BackupService.DueAfter(DateTimeOffset.Parse(last, System.Globalization.CultureInfo.InvariantCulture), new TimeOnly(12, 0), _london))
            .IsEqualTo(DateTimeOffset.Parse(due, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Test]
    public async Task A_time_in_the_skipped_hour_moves_forward()
    {
        // 01:30 doesn't happen in London on 29 March 2026; it reads as 02:30 BST, which is 01:30 UTC.
        var due = BackupService.DueAfter(new DateTimeOffset(2026, 3, 28, 12, 0, 0, TimeSpan.Zero), new TimeOnly(1, 30), _london);

        await Assert.That(due).IsEqualTo(new DateTimeOffset(2026, 3, 29, 1, 30, 0, TimeSpan.Zero));
    }
}
