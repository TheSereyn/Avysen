using Avysen.Core.Backups;

namespace Avysen.Core.Tests.Backups;

public class BackupNamesTests
{
    private static readonly DateTimeOffset _at = new(2026, 12, 6, 12, 0, 5, TimeSpan.Zero);

    [Test]
    [Arguments(BackupKind.Daily, 1, "avysen-backup-20261206T120005Z-daily.zip")]
    [Arguments(BackupKind.Manual, 1, "avysen-backup-20261206T120005Z-manual.zip")]
    [Arguments(BackupKind.BeforeMigration, 1, "avysen-backup-20261206T120005Z-before-migration.zip")]
    [Arguments(BackupKind.BeforeRestore, 3, "avysen-backup-20261206T120005Z-before-restore-3.zip")]
    [Arguments(BackupKind.Daily, 1, "avysen-backup-20261206T120005Z-daily-without-attachments.zip", true)]
    [Arguments(BackupKind.BeforeMigration, 2, "avysen-backup-20261206T120005Z-before-migration-without-attachments-2.zip", true)]
    public async Task Names_and_reads_back_a_backup(BackupKind kind, int number, string name, bool attachmentsLeftOut = false)
    {
        await Assert.That(BackupNames.FileName(_at, kind, number, attachmentsLeftOut)).IsEqualTo(name);
        await Assert.That(BackupNames.TryParse(name, out var createdAt, out var parsedKind, out var parsedLeftOut)).IsTrue();
        await Assert.That(createdAt).IsEqualTo(_at);
        await Assert.That(parsedKind).IsEqualTo(kind);
        await Assert.That(parsedLeftOut).IsEqualTo(attachmentsLeftOut);
    }

    [Test]
    public async Task Writes_the_time_in_utc()
    {
        await Assert.That(BackupNames.FileName(_at.ToOffset(TimeSpan.FromHours(2)), BackupKind.Daily))
            .IsEqualTo("avysen-backup-20261206T120005Z-daily.zip");
    }

    [Test]
    [Arguments("avysen-before-migration-20261203T093000Z.db")]
    [Arguments("avysen-backup-20261206T120005Z-daily.zip.partial")]
    [Arguments("avysen-backup-20261206T120005Z-weekly.zip")]
    [Arguments("avysen-backup-20261306T120005Z-daily.zip")]
    [Arguments("notes.zip")]
    public async Task Ignores_other_files(string name)
    {
        await Assert.That(BackupNames.TryParse(name, out _, out _, out _)).IsFalse();
    }
}
