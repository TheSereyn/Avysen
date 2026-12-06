using Avysen.Core.Areas;
using Avysen.Data.Database;
using Avysen.Data.Records;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Areas;

public sealed class AreaStore(IDbContextFactory<AvysenDbContext> contextFactory) : IAreaStore
{
    public async Task<IReadOnlyList<Area>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Areas.AsNoTracking().ToListAsync(cancellationToken);
    }

    public async Task<Area?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Areas.IncludingArchived().IncludingDeleted().AsNoTracking().SingleOrDefaultAsync(area => area.Id == id, cancellationToken);
    }

    public async Task AddAsync(Area area, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.Areas.Add(area);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(IReadOnlyCollection<Area> areas, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.Areas.UpdateRange(areas);
        await context.SaveChangesAsync(cancellationToken);
    }
}
