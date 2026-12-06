namespace Avysen.Core.Areas;

/// <summary>Stores Areas (decision 0014).</summary>
public interface IAreaStore
{
    /// <summary>Every area that is neither archived nor deleted.</summary>
    Task<IReadOnlyList<Area>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>The area with this ID, even if it is archived or deleted.</summary>
    Task<Area?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task AddAsync(Area area, CancellationToken cancellationToken = default);

    /// <summary>Saves changes to existing areas in one transaction.</summary>
    /// <exception cref="Records.RecordConflictException">One of them was changed since it was read; nothing was saved.</exception>
    Task UpdateAsync(IReadOnlyCollection<Area> areas, CancellationToken cancellationToken = default);
}
