namespace Avysen.UI.Components;

/// <summary>One item of a <see cref="MarginTree"/>. Items under the same parent keep the order they are given in.</summary>
/// <param name="Id">Identifies the item, and is what the tree says when one is opened.</param>
/// <param name="ParentId">The item this one is inside, or null for the top level. An item whose parent isn't in the tree is shown at the top level.</param>
/// <param name="Title">What the row says, and its tooltip when it's too long to fit.</param>
/// <param name="Icon">An icon before the title.</param>
/// <param name="Muted">Draws the title in the supporting colour, for an item that is there but out of the way.</param>
/// <param name="Italic">Draws the title in italics, for an item that is there but out of the way.</param>
/// <param name="Selected">Marks the item as chosen, for a tree that is used to choose items. It is not the open item, which the tree is told separately.</param>
/// <param name="Note">A few words after the title in the supporting colour, such as how the item is chosen. A screen reader reads it after the title.</param>
public sealed record MarginTreeItem(Guid Id, Guid? ParentId, string Title, IconName? Icon = null, bool Muted = false, bool Italic = false, bool Selected = false, string? Note = null);
