namespace Avysen.Core.Records;

/// <summary>
/// The fields every stored record has. The data layer sets them when a record is saved: a UUID v7
/// ID and the created time when it is added, and the updated time and next revision on every save.
/// </summary>
public abstract class Record
{
    public Guid Id { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Incremented on every save. Saving with a stale revision raises <see cref="RecordConflictException"/>.</summary>
    public long Revision { get; set; }

    /// <summary>Archived records are hidden from ordinary queries but kept and restorable.</summary>
    public bool IsArchived { get; set; }

    /// <summary>When the record was moved to the trash, or null if it is not deleted.</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    public bool IsDeleted => DeletedAt is not null;
}
