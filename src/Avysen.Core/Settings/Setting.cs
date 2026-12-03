namespace Avysen.Core.Settings;

/// <summary>One application setting, stored by key. The value is JSON.</summary>
public sealed class Setting
{
    public Guid Id { get; set; }

    public required string Key { get; set; }

    public required string Value { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Incremented on every change; used for optimistic concurrency.</summary>
    public long Revision { get; set; }

    public bool IsArchived { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }
}
