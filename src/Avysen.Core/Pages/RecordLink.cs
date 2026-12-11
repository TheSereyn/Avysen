using Avysen.Core.Records;

namespace Avysen.Core.Pages;

/// <summary>
/// A link from one record to another, such as a page that mentions an Area or embeds a task. Links
/// in a page's content are found when it saves, and replaced each time. A link never owns its target.
/// </summary>
public sealed class RecordLink : Record
{
    public RecordKind SourceKind { get; set; }

    public Guid SourceId { get; set; }

    public RecordKind TargetKind { get; set; }

    public Guid TargetId { get; set; }

    public LinkKind Kind { get; set; }
}

/// <summary>The kinds of record a link can join. Stored as these numbers; never renumber them.</summary>
public enum RecordKind
{
    Page = 0,
    Area = 1,
    Task = 2,
    Attachment = 3,
}

/// <summary>How one record refers to another. Stored as these numbers; never renumber them.</summary>
public enum LinkKind
{
    /// <summary>A link in the text.</summary>
    Mention = 0,

    /// <summary>A live embed, such as a task shown in a page.</summary>
    Embed = 1,
}
