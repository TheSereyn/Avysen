namespace Avysen.Core.Pages;

/// <summary>
/// Something a page can link to: a page or an Area, never a task, which a page shows by embedding it. Its title is
/// the target's current one, or empty if the target is <see cref="LinkTargetState.Missing"/>.
/// </summary>
public sealed record LinkTarget(RecordKind Kind, Guid Id, string Title, LinkTargetState State);

/// <summary>Whether a link's target can still be opened.</summary>
public enum LinkTargetState
{
    Live,
    Archived,
    Deleted,

    /// <summary>It doesn't exist, as when it was deleted for good.</summary>
    Missing,
}
