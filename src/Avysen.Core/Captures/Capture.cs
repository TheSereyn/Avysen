using Avysen.Core.Records;

namespace Avysen.Core.Captures;

/// <summary>Raw input waiting in the Inbox to be processed into a task or a page, or discarded.</summary>
public sealed class Capture : Record
{
    public const int TextMaxLength = 10_000;

    public const int LinkMaxLength = 2_048;

    /// <summary>The text exactly as it was captured. It is kept after processing as the origin of what it produced.</summary>
    public required string Text { get; set; }

    /// <summary>An optional http or https address that came with the text.</summary>
    public string? Link { get; set; }

    public CaptureState State { get; set; }

    /// <summary>When it was processed or discarded, or null while it is new.</summary>
    public DateTimeOffset? ProcessedAt { get; set; }
}

/// <summary>Stored as these numbers; never renumber them.</summary>
public enum CaptureState
{
    New = 0,
    Processed = 1,
    Discarded = 2,
}

/// <summary>A record that processing a capture produced: the link from a capture to what came of it.</summary>
public sealed class CaptureOutput : Record
{
    public Guid CaptureId { get; set; }

    public CaptureOutputKind Kind { get; set; }

    /// <summary>The ID of the produced record, of the type <see cref="Kind"/> names.</summary>
    public Guid RecordId { get; set; }
}

/// <summary>The types of record a capture can produce. Stored as these numbers; never renumber them.</summary>
public enum CaptureOutputKind
{
    Task = 0,
    Page = 1,
}
