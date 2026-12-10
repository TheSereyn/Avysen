using Avysen.Core.Pages;
using Avysen.Data.Database;
using Avysen.Data.Records;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Pages;

public sealed class PageStore(IDbContextFactory<AvysenDbContext> contextFactory) : IPageStore
{
    public async Task<IReadOnlyList<LibraryPage>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Pages.AsNoTracking().ToListAsync(cancellationToken);
    }

    public async Task<LibraryPage?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Pages.IncludingArchived().IncludingDeleted().AsNoTracking().SingleOrDefaultAsync(page => page.Id == id, cancellationToken);
    }

    public async Task AddAsync(LibraryPage page, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.Pages.Add(page);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(IReadOnlyCollection<LibraryPage> pages, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.Pages.UpdateRange(pages);
        await context.SaveChangesAsync(cancellationToken);
    }
}
