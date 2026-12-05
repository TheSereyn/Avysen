namespace Avysen.Core.Records;

/// <summary>
/// A record was changed or removed by another save since it was read, so this save was refused.
/// Nothing was written. The UI shows the conflict and lets the user reload; it never overwrites.
/// </summary>
public sealed class RecordConflictException(string recordType, Guid recordId, Exception? innerException = null)
    : Exception($"The {recordType} record was changed by another save since it was read.", innerException)
{
    /// <summary>The record type's name, such as <c>WorkTask</c>.</summary>
    public string RecordType { get; } = recordType;

    public Guid RecordId { get; } = recordId;
}
