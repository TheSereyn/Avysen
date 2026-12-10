using Avysen.Core.Pages;
using Avysen.Core.Tasks;

namespace Avysen.Core.Export;

/// <summary>
/// Everything a page's Markdown is written from besides its document, all looked up beforehand, so that writing
/// it is the same every time for the same sources.
/// </summary>
public sealed class MarkdownSources
{
    /// <summary>The page's title, the file's first heading.</summary>
    public required string Title { get; init; }

    /// <summary>The day of the export, which snapshots of tasks are dated with.</summary>
    public required DateOnly Date { get; init; }

    /// <summary>What each linked page or Area is shown as: its title, or Missing page or Missing area.</summary>
    public IReadOnlyDictionary<(RecordKind Kind, Guid Id), string> LinkTexts { get; init; } = new Dictionary<(RecordKind, Guid), string>();

    /// <summary>Each embedded task that still exists and isn't in the trash.</summary>
    public IReadOnlyDictionary<Guid, TaskSnapshot> Tasks { get; init; } = new Dictionary<Guid, TaskSnapshot>();

    /// <summary>What each embedded task list showed, by its settings.</summary>
    public IReadOnlyDictionary<TaskListEmbed, TaskListSnapshot> TaskLists { get; init; } = new Dictionary<TaskListEmbed, TaskListSnapshot>();

    /// <summary>Each exported attachment's path, relative to the Markdown file, with / between folders.</summary>
    public IReadOnlyDictionary<Guid, string> Files { get; init; } = new Dictionary<Guid, string>();
}

/// <summary>A task as an export shows it.</summary>
/// <param name="Title">The task's title.</param>
/// <param name="Status">Its status, which says whether its box is ticked.</param>
/// <param name="Due">When it's due, already in words, or null.</param>
/// <param name="Priority">Its priority, shown unless it has none.</param>
public sealed record TaskSnapshot(string Title, WorkTaskStatus Status, string? Due, Priority Priority);

/// <summary>A task list as an export shows it.</summary>
/// <param name="Summary">What the list shows, as <see cref="TaskListEmbed.Describe"/> says it.</param>
/// <param name="Tasks">The tasks it showed, or null when it asks for the page's Area and the page has none.</param>
public sealed record TaskListSnapshot(string Summary, IReadOnlyList<TaskSnapshot>? Tasks);
