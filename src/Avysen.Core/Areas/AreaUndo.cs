namespace Avysen.Core.Areas;

/// <summary>
/// What archiving or deleting an area changed, so <see cref="AreaService.UndoAsync"/> can put back
/// exactly those areas. Each copy carries the revision it was saved with, so a change made since
/// conflicts rather than being overwritten.
/// </summary>
public sealed record AreaUndo(AreaUndo.Action Kind, IReadOnlyList<Area> Areas)
{
    public enum Action
    {
        Archive,
        Delete,
    }

    internal static AreaUndo Of(Action kind, IEnumerable<Area> areas) => new(kind, areas.Select(Copy).ToList());

    internal static Area Copy(Area area) => new()
    {
        Id = area.Id,
        Name = area.Name,
        ParentId = area.ParentId,
        Colour = area.Colour,
        CreatedAt = area.CreatedAt,
        UpdatedAt = area.UpdatedAt,
        Revision = area.Revision,
        IsArchived = area.IsArchived,
        DeletedAt = area.DeletedAt,
    };
}
