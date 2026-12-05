namespace Avysen.Core.Areas;

/// <summary>An area and its sub-areas, sorted by name.</summary>
public sealed record AreaNode(Area Area, IReadOnlyList<AreaNode> Children, int Depth);
