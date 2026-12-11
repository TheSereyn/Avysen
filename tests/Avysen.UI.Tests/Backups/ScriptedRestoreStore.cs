using Avysen.Core.Backups;

namespace Avysen.UI.Tests.Backups;

/// <summary>Restores that only record what was asked, with a check that can be made to fail.</summary>
internal sealed class ScriptedRestoreStore : IRestoreStore
{
    public string? Refusal { get; set; }

    public bool AttachmentsLeftOut { get; set; }

    public List<string> Checked { get; } = [];

    public List<string> Staged { get; } = [];

    public Task<BackupDetails> CheckAsync(string archivePath, CancellationToken cancellationToken = default)
    {
        Checked.Add(archivePath);
        return Refusal is { } refusal
            ? throw new BackupException(refusal)
            : Task.FromResult(new BackupDetails(new DateTimeOffset(2026, 6, 30, 11, 0, 0, TimeSpan.Zero), BackupKind.Daily, "0.2.0", 1234, AttachmentsLeftOut));
    }

    public Task StageAsync(string archivePath, CancellationToken cancellationToken = default)
    {
        Staged.Add(archivePath);
        return Task.CompletedTask;
    }
}
