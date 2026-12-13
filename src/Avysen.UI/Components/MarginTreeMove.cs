namespace Avysen.UI.Components;

/// <summary>An item of a <see cref="MarginTree"/> that was dragged onto another, or onto the top level.</summary>
/// <param name="ItemId">The item that was dragged.</param>
/// <param name="ParentId">The item it was dropped onto, which it should now be inside, or null for the top level.</param>
public sealed record MarginTreeMove(Guid ItemId, Guid? ParentId);
