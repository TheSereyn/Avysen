using Avysen.Core.Pages;
using Avysen.Core.Records;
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

    public async Task<IReadOnlyList<LibraryPage>> ListAllAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Pages.IncludingArchived().IncludingDeleted().AsNoTracking().ToListAsync(cancellationToken);
    }

    public async Task<LibraryPage?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Pages.IncludingArchived().IncludingDeleted().AsNoTracking().SingleOrDefaultAsync(page => page.Id == id, cancellationToken);
    }

    public async Task AddAsync(LibraryPage page, PageContent? content = null, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.Pages.Add(page);
        if (content is not null)
        {
            content.Id = page.Id;
            context.PageContents.Add(content);
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(IReadOnlyCollection<LibraryPage> pages, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.Pages.UpdateRange(pages);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<PageContent?> FindContentAsync(Guid pageId, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.PageContents.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(content => content.Id == pageId, cancellationToken);
    }

    public Task SaveContentAsync(PageContent content, IReadOnlyCollection<RecordLink> links, CancellationToken cancellationToken = default) =>
        SaveContentAsync(null, content, links, cancellationToken);

    public Task StartFromTemplateAsync(LibraryPage page, PageContent content, CancellationToken cancellationToken = default) =>
        SaveContentAsync(page, content, [], cancellationToken);

    /// <summary>Saves the content and the links found in it, and with them the page, if one is given, in one transaction.</summary>
    private async Task SaveContentAsync(LibraryPage? page, PageContent content, IReadOnlyCollection<RecordLink> links, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (page is not null)
        {
            context.Pages.Update(page);
        }

        var adding = content.Revision == 0;
        if (adding)
        {
            context.PageContents.Add(content);
        }
        else
        {
            context.PageContents.Update(content);
        }

        // The links found in content are derived from it, so the old ones go and the new ones take their place.
        var found = await context.Links.IgnoreQueryFilters()
            .Where(link => link.SourceKind == RecordKind.Page && link.SourceId == content.Id && (link.Kind == LinkKind.Mention || link.Kind == LinkKind.Embed))
            .ToListAsync(cancellationToken);
        context.Links.RemoveRange(found);
        context.Links.AddRange(links);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (adding)
        {
            // Someone else saved the page's first content since it was read as empty.
            await using var check = await contextFactory.CreateDbContextAsync(cancellationToken);
            if (await check.PageContents.IgnoreQueryFilters().AnyAsync(stored => stored.Id == content.Id, cancellationToken))
            {
                throw new RecordConflictException(nameof(PageContent), content.Id, exception);
            }

            throw;
        }
    }

    public async Task<IReadOnlyDictionary<Guid, DateTimeOffset>> ListContentEditedAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var edited = await context.PageContents.IgnoreQueryFilters().AsNoTracking()
            .Select(content => new { content.Id, content.UpdatedAt })
            .ToListAsync(cancellationToken);
        return edited.ToDictionary(content => content.Id, content => content.UpdatedAt);
    }

    public async Task<IReadOnlyList<RecordLink>> ListLinksToAsync(RecordKind kind, Guid id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Links.AsNoTracking().Where(link => link.TargetKind == kind && link.TargetId == id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RecordLink>> ListLinksFromAsync(RecordKind kind, Guid id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Links.AsNoTracking().Where(link => link.SourceKind == kind && link.SourceId == id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AreaPageEntry>> ListAreaEntriesAsync(Guid areaId, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.AreaPages.AsNoTracking().Where(entry => entry.AreaId == areaId).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AreaPageEntry>> ListAreaEntriesForPagesAsync(IReadOnlyCollection<Guid> pageIds, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.AreaPages.AsNoTracking().Where(entry => pageIds.Contains(entry.PageId)).ToListAsync(cancellationToken);
    }

    public async Task SaveAreaEntriesAsync(
        IReadOnlyCollection<AreaPageEntry> added,
        IReadOnlyCollection<AreaPageEntry> changed,
        IReadOnlyCollection<AreaPageEntry> removed,
        CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.AreaPages.AddRange(added);
        context.AreaPages.UpdateRange(changed);
        // Removing checks the revision too, so an entry changed since it was read conflicts rather than going.
        context.AreaPages.RemoveRange(removed);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (added.Count > 0 && exception is not DbUpdateConcurrencyException)
        {
            // Someone else gave a page an entry in the Area since it was read as having none.
            await using var check = await contextFactory.CreateDbContextAsync(cancellationToken);
            var pageIds = added.Select(entry => entry.PageId).ToList();
            var taken = await check.AreaPages.IgnoreQueryFilters().AsNoTracking()
                .Where(stored => pageIds.Contains(stored.PageId))
                .Select(stored => new { stored.Id, stored.AreaId, stored.PageId })
                .ToListAsync(cancellationToken);
            if (taken.FirstOrDefault(stored => added.Any(entry => entry.AreaId == stored.AreaId && entry.PageId == stored.PageId)) is { } duplicate)
            {
                throw new RecordConflictException(nameof(AreaPageEntry), duplicate.Id, exception);
            }

            throw;
        }
    }
}
