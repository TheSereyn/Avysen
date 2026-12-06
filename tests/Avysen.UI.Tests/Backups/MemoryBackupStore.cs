using Avysen.Core.Backups;

namespace Avysen.UI.Tests.Backups;

/// <summary>Backups as entries in memory, by folder, stamped with the fake clock's time.</summary>
internal sealed class MemoryBackupStore(TimeProvider time) : IBackupStore
{
    private readonly Dictionary<string, List<Backup>> _folders = [];

    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "avysen-memory-backups");

    /// <summary>Makes each copy fail, as if the second folder had gone.</summary>

    public bool FailCreates { get; set; }

    public bool FailCopies { get; set; }

    public Task<Backup> CreateAsync(BackupKind kind, CancellationToken cancellationToken = default)
    {
        if (FailCreates)
        {
            throw new BackupException("The backup couldn't be taken.");
        }

        var createdAt = time.GetUtcNow();
        return Task.FromResult(Add(Folder, new Backup(Path.Combine(Folder, BackupNames.FileName(createdAt, kind, Entries(Folder).Count + 1)), createdAt, kind, 100)));
    }

    public Task<Backup> CopyAsync(Backup backup, string folder, CancellationToken cancellationToken = default)
    {
        if (FailCopies)
        {
            throw new BackupException("The backup couldn't be copied to the second folder.");
        }

        return Task.FromResult(Add(folder, backup with { Path = Path.Combine(folder, Path.GetFileName(backup.Path)) }));
    }

    public IReadOnlyList<Backup> List(string folder) =>
        [.. Entries(folder).OrderByDescending(backup => backup.CreatedAt).ThenByDescending(backup => backup.Path, StringComparer.Ordinal)];

    public void Delete(Backup backup) => Entries(Path.GetDirectoryName(backup.Path)!).Remove(backup);

    /// <summary>Puts a backup in a folder as if an earlier run had taken it.</summary>
    public Backup Add(string folder, Backup backup)
    {
        Entries(folder).Add(backup);
        return backup;
    }

    private List<Backup> Entries(string folder)
    {
        if (!_folders.TryGetValue(folder, out var entries))
        {
            entries = [];
            _folders[folder] = entries;
        }

        return entries;
    }
}
