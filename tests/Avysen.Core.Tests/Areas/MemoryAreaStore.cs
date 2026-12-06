using Avysen.Core.Areas;
using Avysen.Core.Records;

namespace Avysen.Core.Tests.Areas;

/// <summary>An area store in memory that hands out copies and checks revisions like the real one.</summary>
internal sealed class MemoryAreaStore : IAreaStore
{
    private readonly Dictionary<Guid, Area> _areas = [];

    public IEnumerable<Area> All => _areas.Values.Select(Copy);

    public Task<IReadOnlyList<Area>> ListAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Area>>(_areas.Values.Where(area => !area.IsArchived && area.DeletedAt is null).Select(Copy).ToList());

    public Task<Area?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_areas.TryGetValue(id, out var area) ? Copy(area) : null);

    public Task AddAsync(Area area, CancellationToken cancellationToken = default)
    {
        area.Id = Guid.CreateVersion7();
        area.Revision = 1;
        _areas[area.Id] = Copy(area);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(IReadOnlyCollection<Area> areas, CancellationToken cancellationToken = default)
    {
        if (areas.FirstOrDefault(area => !_areas.TryGetValue(area.Id, out var stored) || stored.Revision != area.Revision) is { } stale)
        {
            throw new RecordConflictException(nameof(Area), stale.Id);
        }

        foreach (var area in areas)
        {
            area.Revision++;
            _areas[area.Id] = Copy(area);
        }

        return Task.CompletedTask;
    }

    /// <summary>Changes a stored area behind the caller's back, as another window would.</summary>
    public void ChangeElsewhere(Guid id) => _areas[id].Revision++;

    private static Area Copy(Area area) => new()
    {
        Id = area.Id,
        Name = area.Name,
        ParentId = area.ParentId,
        Colour = area.Colour,
        Revision = area.Revision,
        IsArchived = area.IsArchived,
        DeletedAt = area.DeletedAt,
        CreatedAt = area.CreatedAt,
        UpdatedAt = area.UpdatedAt,
    };
}
