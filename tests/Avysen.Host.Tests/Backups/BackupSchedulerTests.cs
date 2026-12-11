using Avysen.Core.Backups;
using Avysen.Core.Settings;
using Avysen.Core.Time;
using Avysen.Host.Backups;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Host.Tests.Backups;

public sealed class BackupSchedulerTests : IDisposable
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly ScriptedBackupStore _store;
    private readonly BackupService _backups;
    private readonly List<(string Title, string Body)> _notices = [];
    private readonly ShellNotifications _notifications = new();
    private readonly BackupScheduler _scheduler;

    public BackupSchedulerTests()
    {
        _time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/London"));
        _store = new ScriptedBackupStore(_time);
        _backups = new BackupService(_store, new SettingsService(new MemorySettings()), new UserClock(_time));
        _notifications.Connect((title, body) =>
        {
            lock (_notices)
            {
                _notices.Add((title, body));
            }

            return Task.CompletedTask;
        });
        _scheduler = new BackupScheduler(_backups, _notifications, _time, NullLogger<BackupScheduler>.Instance);
    }

    public void Dispose()
    {
        _scheduler.Dispose();
        _backups.Dispose();
    }

    [Test]
    public async Task Takes_a_daily_backup_at_once_when_there_is_none()
    {
        await _scheduler.StartAsync(CancellationToken.None);

        await Until(() => _store.Taken.Count == 1);
        await _scheduler.StopAsync(CancellationToken.None);

        await Assert.That(_store.Taken.Single()).IsEqualTo((BackupKind.Daily, _time.GetUtcNow()));
    }

    [Test]
    public async Task Takes_the_next_one_at_the_chosen_time()
    {
        // Taken at 10:00 London time today, so the next is due at noon.
        _store.Add(new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero));
        await _scheduler.StartAsync(CancellationToken.None);

        await Advance(TimeSpan.FromMinutes(119));
        await Assert.That(_store.Taken).IsEmpty();

        await Advance(TimeSpan.FromMinutes(1));
        await Until(() => _store.Taken.Count == 1);
        await _scheduler.StopAsync(CancellationToken.None);
        await Assert.That(_store.Taken.Single().At).IsEqualTo(new DateTimeOffset(2026, 7, 1, 11, 0, 0, TimeSpan.Zero));
    }

    [Test]
    public async Task Takes_a_missed_backup_when_the_host_starts()
    {
        _store.Add(new DateTimeOffset(2026, 6, 28, 11, 0, 0, TimeSpan.Zero));

        await _scheduler.StartAsync(CancellationToken.None);

        await Until(() => _store.Taken.Count == 1);
        await _scheduler.StopAsync(CancellationToken.None);
    }

    [Test]
    public async Task Moves_to_a_new_time_at_once()
    {
        _store.Add(new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero));
        await _scheduler.StartAsync(CancellationToken.None);
        await Advance(TimeSpan.FromMinutes(1));

        await _backups.SetTimeAsync(new TimeOnly(10, 5));
        await Advance(TimeSpan.FromMinutes(4));

        await Until(() => _store.Taken.Count == 1);
        await _scheduler.StopAsync(CancellationToken.None);
    }

    [Test]
    public async Task Says_once_that_backups_are_failing_and_tries_again_hourly()
    {
        _store.Failing = true;
        await _scheduler.StartAsync(CancellationToken.None);
        // It says so once it has worked out when to try again, so the clock mustn't move before then.
        await Until(() => _notices.Count == 1);

        await Advance(TimeSpan.FromMinutes(59));
        await Assert.That(_store.Attempts).IsEqualTo(1);
        await AdvanceUntil(() => _store.Attempts == 2);

        _store.Failing = false;
        await Advance(TimeSpan.FromMinutes(59));
        await Assert.That(_store.Taken).IsEmpty();
        await AdvanceUntil(() => _store.Taken.Count == 1);
        await _scheduler.StopAsync(CancellationToken.None);

        await Assert.That(_notices.Select(notice => notice.Title)).IsEquivalentTo(["Backup failed"]);
    }

    [Test]
    public async Task Survives_an_unexpected_failure_and_tries_again_hourly()
    {
        _store.Throw = () => new IOException("The disk went away.");
        await _scheduler.StartAsync(CancellationToken.None);
        await Until(() => _store.Attempts == 1);
        await Until(() => _notices.Count == 1);

        await Assert.That(_scheduler.ExecuteTask!.IsCompleted).IsFalse();
        await Advance(TimeSpan.FromMinutes(59));
        await AdvanceUntil(() => _store.Attempts == 2);
        await _scheduler.StopAsync(CancellationToken.None);

        await Assert.That(_notices.Single()).IsEqualTo(("Backup failed", "Today's backup couldn't be taken. Avysen will try again in an hour. The logs have the details."));
    }

    [Test]
    public async Task Survives_a_backups_folder_it_cannot_read()
    {
        _store.FailLists = true;
        await _scheduler.StartAsync(CancellationToken.None);
        await Until(() => _notices.Count == 1);

        await Assert.That(_scheduler.ExecuteTask!.IsCompleted).IsFalse();
        await Assert.That(_notices.Single().Title).IsEqualTo("Backup failed");

        _store.FailLists = false;
        await Advance(TimeSpan.FromMinutes(59));
        await AdvanceUntil(() => _store.Taken.Count == 1);
        await _scheduler.StopAsync(CancellationToken.None);
    }

    [Test]
    public async Task Says_when_an_old_backup_cannot_be_removed()
    {
        await _backups.SetKeepAsync(1);
        _store.Add(new DateTimeOffset(2026, 6, 28, 11, 0, 0, TimeSpan.Zero));
        _store.FailDeletes = true;

        await _scheduler.StartAsync(CancellationToken.None);
        await Until(() => _notices.Count == 1);

        await Assert.That(_scheduler.ExecuteTask!.IsCompleted).IsFalse();
        await _scheduler.StopAsync(CancellationToken.None);
        await Assert.That(_store.Taken).Count().IsEqualTo(1);
        await Assert.That(_notices.Single()).IsEqualTo(("Backup needs attention", "Today's backup was taken. Some old backups couldn't be removed. The logs have the details."));
    }

    [Test]
    public async Task Says_when_attachments_could_not_be_backed_up()
    {
        _store.MissingAttachments = 3;

        await _scheduler.StartAsync(CancellationToken.None);
        await Until(() => _notices.Count == 1);

        await _scheduler.StopAsync(CancellationToken.None);
        await Assert.That(_notices.Single()).IsEqualTo(("Backup needs attention", "Today's backup was taken. 3 attachments couldn't be backed up, because their files are missing or damaged."));
    }

    /// <summary>Moves the fake clock in steps no longer than the scheduler's longest wait, letting it run between them.</summary>
    private async Task Advance(TimeSpan by)
    {
        while (by > TimeSpan.Zero)
        {
            var step = by < TimeSpan.FromMinutes(1) ? by : TimeSpan.FromMinutes(1);
            await Task.Delay(20);
            _time.Advance(step);
            by -= step;
        }

        await Task.Delay(50);
    }

    /// <summary>
    /// Moves the fake clock on a minute at a time until something happens. On a busy machine the clock can move
    /// between the scheduler reading it and starting to wait, which makes it a minute or so late.
    /// </summary>
    private async Task AdvanceUntil(Func<bool> condition)
    {
        for (var minutes = 0; minutes < 15 && !condition(); minutes++)
        {
            await Advance(TimeSpan.FromMinutes(1));
        }

        await Until(condition);
    }

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The scheduler didn't do what was expected in time.");
            }

            await Task.Delay(10);
        }
    }

    private sealed class ScriptedBackupStore(TimeProvider time) : IBackupStore
    {
        private readonly List<Backup> _backups = [];

        public string Folder { get; } = Path.Combine(Path.GetTempPath(), "avysen-scheduler");

        public List<(BackupKind Kind, DateTimeOffset At)> Taken { get; } = [];

        public bool Failing { get; set; }

        /// <summary>An exception other than <see cref="BackupException"/> to throw when taking a backup.</summary>
        public Func<Exception>? Throw { get; set; }

        public bool FailLists { get; set; }

        public bool FailDeletes { get; set; }

        public int MissingAttachments { get; set; }

        public int Attempts { get; private set; }

        public void Add(DateTimeOffset at) => _backups.Add(new Backup(Path.Combine(Folder, $"{at.Ticks}"), at, BackupKind.Daily, 1));

        public Task<TakenBackup> CreateAsync(BackupKind kind, bool includeAttachments = true, CancellationToken cancellationToken = default)
        {
            Attempts++;
            if (Throw is { } exception)
            {
                throw exception();
            }

            if (Failing)
            {
                throw new BackupException("The backup couldn't be taken.");
            }

            var at = time.GetUtcNow();
            Taken.Add((kind, at));
            var backup = new Backup(Path.Combine(Folder, $"{at.Ticks}-{Taken.Count}"), at, kind, 1);
            _backups.Add(backup);
            return Task.FromResult(new TakenBackup(backup, MissingAttachments));
        }

        public Task<Backup> CopyAsync(Backup backup, string folder, CancellationToken cancellationToken = default) => Task.FromResult(backup);

        public IReadOnlyList<Backup> List(string folder) => FailLists
            ? throw new BackupException("The folder of backups couldn't be read.")
            : [.. _backups.OrderByDescending(backup => backup.CreatedAt)];

        public void Delete(Backup backup)
        {
            if (FailDeletes)
            {
                throw new BackupException("An old backup couldn't be deleted.");
            }

            _backups.Remove(backup);
        }
    }

    private sealed class MemorySettings : ISettingsStore
    {
        private readonly Dictionary<string, string> _values = [];

        public Task<string?> FindValueAsync(string name, CancellationToken cancellationToken = default) =>
            Task.FromResult(_values.GetValueOrDefault(name));

        public Task SaveValueAsync(string name, string json, CancellationToken cancellationToken = default)
        {
            _values[name] = json;
            return Task.CompletedTask;
        }
    }
}
