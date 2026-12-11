using Avysen.Core.Backups;

namespace Avysen.UI.Tests.Backups;

/// <summary>Backups as entries in memory, by folder, stamped with the fake clock's time.</summary>
internal sealed class MemoryBackupStore(TimeProvider time) : IBackupStore
{
    private readonly Dictionary<string, List<Backup>> _folders = [];

    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "avysen-memory-backups");

    public bool FailCreates { get; set; }

    /// <summary>How many attachments each backup says it had to leave out.</summary>
    public int MissingAttachments { get; set; }

    /// <summary>Makes each copy fail, as if the second folder had gone.</summary>
    public bool FailCopies { get; set; }

    /// <summary>Makes listing any folder fail, as if it couldn't be read.</summary>
    public bool FailLists { get; set; }

    /// <summary>Paths of backups that can't be deleted, as if another program had them open.</summary>
    public HashSet<string> Locked { get; } = [];

    public Task<TakenBackup> CreateAsync(BackupKind kind, bool includeAttachments = true, CancellationToken cancellationToken = default)
    {
        if (FailCreates)
        {
            throw new BackupException("The backup couldn't be taken.");
        }

        var createdAt = time.GetUtcNow();
        var path = Path.Combine(Folder, BackupNames.FileName(createdAt, kind, Entries(Folder).Count + 1, !includeAttachments));
        return Task.FromResult(new TakenBackup(Add(Folder, new Backup(path, createdAt, kind, 100, !includeAttachments)), MissingAttachments));
    }

    public Task<Backup> CopyAsync(Backup backup, string folder, CancellationToken cancellationToken = default)
    {
        if (FailCopies)
        {
            throw new BackupException("The backup couldn't be copied to the second folder.");
        }

        return Task.FromResult(Add(folder, backup with { Path = Path.Combine(folder, Path.GetFileName(backup.Path)) }));
    }

    public IReadOnlyList<Backup> List(string folder) => FailLists
        ? throw new BackupException("The folder of backups couldn't be read.")
        : [.. Entries(folder).OrderByDescending(backup => backup.CreatedAt).ThenByDescending(backup => backup.Path, StringComparer.Ordinal)];

    public void Delete(Backup backup)
    {
        if (Locked.Contains(backup.Path))
        {
            throw new BackupException("An old backup couldn't be deleted.");
        }

        Entries(Path.GetDirectoryName(backup.Path)!).Remove(backup);
    }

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
