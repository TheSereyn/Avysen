using Avysen.Core.Pages;

namespace Avysen.UI.Pages;

/// <summary>A link target as the editor island reads it: kinds and states as lowercase words, the ID as the document writes it.</summary>
public sealed record EditorLinkTarget(string Kind, string Id, string Title, string State)
{
    public static EditorLinkTarget From(LinkTarget target) => new(
        target.Kind == RecordKind.Area ? "area" : "page",
        target.Id.ToString("D"),
        target.Title,
        target.State switch
        {
            LinkTargetState.Archived => "archived",
            LinkTargetState.Deleted => "deleted",
            LinkTargetState.Missing => "missing",
            _ => "live",
        });

    /// <summary>The kind of record a link in the document names, or null if it names none a link can go to.</summary>
    public static RecordKind? KindOf(string kind) => kind switch
    {
        "page" => RecordKind.Page,
        "area" => RecordKind.Area,
        _ => null,
    };
}
