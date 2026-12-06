using Avysen.Core.Backups;
using Avysen.Core.Settings;
using Avysen.Core.Tests.Settings;
using Avysen.Core.Time;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Core.Tests.Backups;

public sealed class RestoreServiceTests : IDisposable
{
    private const string Archive = "/backups/avysen-backup-20260630T110000Z-daily.zip";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly List<string> _steps = [];
    private readonly ScriptedRestoreStore _store;
    private readonly MemoryBackupStore _backupStore;
    private readonly BackupService _backups;
    private readonly AppRestart _restart = new();
    private readonly RestoreService _restore;

    public RestoreServiceTests()
    {
        _store = new ScriptedRestoreStore(_steps);
        _backupStore = new MemoryBackupStore(_time);
        _backups = new BackupService(_backupStore, new SettingsService(new MemorySettingsStore()), new UserClock(_time));
        _backups.Changed += () =>
        {
            _steps.Add("backed up");
            return Task.CompletedTask;
        };
        _restore = new RestoreService(_store, _backups, _restart);
    }

    public void Dispose() => _backups.Dispose();

    [Test]
    public async Task Checks_then_backs_up_then_stages_then_restarts()
    {
        using var connected = _restart.Connect(() =>
        {
            _steps.Add("restart");
            return Task.CompletedTask;
        });

        var restarting = await _restore.RestoreAsync(Archive);

        await Assert.That(restarting).IsTrue();
        await Assert.That(_steps).IsEquivalentTo(["check", "backed up", "stage", "restart"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(_backupStore.List(_backupStore.Folder).Single().Kind).IsEqualTo(BackupKind.BeforeRestore);
    }

    [Test]
    public async Task Changes_nothing_when_the_check_fails()
    {
        _store.FailCheck = true;

        await Assert.That(() => _restore.RestoreAsync(Archive)).Throws<BackupException>();

        await Assert.That(_steps).IsEquivalentTo(["check"]);
        await Assert.That(_backupStore.List(_backupStore.Folder)).IsEmpty();
    }

    [Test]
    public async Task Stages_nothing_when_the_current_data_cannot_be_backed_up()
    {
        _backupStore.FailCreates = true;

        await Assert.That(() => _restore.RestoreAsync(Archive)).Throws<BackupException>();

        await Assert.That(_steps).IsEquivalentTo(["check"]);
    }

    [Test]
    public async Task Says_when_the_user_must_restart()
    {
        var restarting = await _restore.RestoreAsync(Archive);

        await Assert.That(restarting).IsFalse();
        await Assert.That(_restore.CanRestart).IsFalse();
        await Assert.That(_steps).Contains("stage");
    }

    [Test]
    public async Task Restarting_is_available_only_while_connected()
    {
        var connected = _restart.Connect(() => Task.CompletedTask);
        await Assert.That(_restore.CanRestart).IsTrue();

        connected.Dispose();

        await Assert.That(_restore.CanRestart).IsFalse();
    }

    private sealed class ScriptedRestoreStore(List<string> steps) : IRestoreStore
    {
        public bool FailCheck { get; set; }

        public Task<BackupDetails> CheckAsync(string archivePath, CancellationToken cancellationToken = default)
        {
            steps.Add("check");
            return FailCheck
                ? throw new BackupException("This backup can't be restored.")
                : Task.FromResult(new BackupDetails(new DateTimeOffset(2026, 6, 30, 11, 0, 0, TimeSpan.Zero), BackupKind.Daily, "0.2.0", 12));
        }

        public Task StageAsync(string archivePath, CancellationToken cancellationToken = default)
        {
            steps.Add("stage");
            return Task.CompletedTask;
        }
    }
}
