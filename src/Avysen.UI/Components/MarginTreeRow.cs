namespace Avysen.UI.Components;

/// <summary>What the line beside a row shows.</summary>
public enum MarginTreeMarker
{
    None,

    /// <summary>A small dot: the open item is inside this one.</summary>
    Inside,

    /// <summary>A large dot: this is the open item.</summary>
    Open,

    /// <summary>
    /// Both, one above the other: the open item is inside this one, which is collapsed, so it has no row of its own
    /// to carry its dot.
    /// </summary>
    InsideAndOpen,
}

/// <summary>One row of a <see cref="MarginTree"/> as it is drawn: an item, where it is and what is beside it on the line.</summary>
/// <param name="Item">The item.</param>
/// <param name="Level">How deep it is, from 1 for the top level.</param>
/// <param name="Position">Its place among the items under the same parent, from 1.</param>
/// <param name="SiblingCount">How many items are under that parent.</param>
/// <param name="HasChildren">Whether it holds other items, shown or not.</param>
/// <param name="IsExpanded">Whether the items it holds are shown. False when it holds none.</param>
/// <param name="Marker">What the line shows beside it.</param>
public sealed record MarginTreeRow(MarginTreeItem Item, int Level, int Position, int SiblingCount, bool HasChildren, bool IsExpanded, MarginTreeMarker Marker)
{
    public Guid Id => Item.Id;
}
