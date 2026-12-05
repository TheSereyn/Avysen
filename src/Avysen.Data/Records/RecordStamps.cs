using Avysen.Core.Records;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Avysen.Data.Records;

/// <summary>
/// Sets the times and revision on records about to be saved, and puts them back if the save fails so
/// the caller's objects still match the database.
/// </summary>
internal sealed class RecordStamps
{
    private readonly List<(Record Record, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, long Revision)> _previous = [];

    public static RecordStamps Apply(ChangeTracker changeTracker, DateTimeOffset now)
    {
        var stamps = new RecordStamps();
        foreach (var entry in changeTracker.Entries<Record>())
        {
            var record = entry.Entity;
            switch (entry.State)
            {
                case EntityState.Added:
                    stamps._previous.Add((record, record.CreatedAt, record.UpdatedAt, record.Revision));
                    record.CreatedAt = now;
                    record.UpdatedAt = now;
                    record.Revision = 1;
                    break;

                case EntityState.Modified:
                    stamps._previous.Add((record, record.CreatedAt, record.UpdatedAt, record.Revision));
                    // The revision read from the database stays the original value, so the update
                    // only matches a row that nobody else has saved since.
                    var revision = entry.Property(r => r.Revision);
                    revision.CurrentValue = revision.OriginalValue + 1;
                    record.UpdatedAt = now;
                    break;
            }
        }

        return stamps;
    }

    public void Undo()
    {
        foreach (var (record, createdAt, updatedAt, revision) in _previous)
        {
            record.CreatedAt = createdAt;
            record.UpdatedAt = updatedAt;
            record.Revision = revision;
        }
    }

    public static RecordConflictException Conflict(DbUpdateConcurrencyException exception)
    {
        var entry = exception.Entries.FirstOrDefault();
        var recordType = entry?.Metadata.ClrType.Name ?? "unknown";
        var recordId = entry?.Entity is Record record ? record.Id : Guid.Empty;
        return new RecordConflictException(recordType, recordId, exception);
    }
}
