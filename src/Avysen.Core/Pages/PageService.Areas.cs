using Avysen.Core.Areas;
using Avysen.Core.Records;

namespace Avysen.Core.Pages;

/// <summary>
/// Puts pages in Areas (decision 0026). An Area holds the pages added to it, and each brings the pages inside it
/// unless they are hidden in that Area. Moving a page needs nothing here: one moved inside an added page joins its
/// Areas, and one moved out leaves them, unless it was added itself.
/// </summary>
public sealed partial class PageService
{
    /// <summary>
    /// An Area's live pages as a tree, each level sorted by title, and how each is in the Area. A page shows under
    /// its parent when its parent is in the tree too, and at the top level otherwise. The Area's sub-areas' pages
    /// aren't in it.
    /// </summary>
    /// <param name="areaId">The Area.</param>
    /// <param name="includeHidden">Whether to include the pages hidden in the Area and those inside them.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public async Task<IReadOnlyList<AreaPageNode>> GetAreaTreeAsync(Guid areaId, bool includeHidden = false, CancellationToken cancellationToken = default)
    {
        var pages = await store.ListAllAsync(cancellationToken);
        var states = AreaMembership.StatesIn(pages, await store.ListAreaEntriesAsync(areaId, cancellationToken));
        var inTree = pages
            .Where(page => !page.IsArchived && !page.IsDeleted && states.TryGetValue(page.Id, out var state)
                && (includeHidden || state is AreaPageState.Added or AreaPageState.Included))
            .ToList();
        var ids = inTree.Select(page => page.Id).ToHashSet();
        var children = inTree.ToLookup(page => page.ParentId is { } parent && ids.Contains(parent) ? page.ParentId : null);

        IReadOnlyList<AreaPageNode> Level(Guid? parentId, int depth) =>
            children[parentId]
                .OrderBy(page => page.DisplayTitle, AreaService.NameOrder)
                .ThenBy(page => page.CreatedAt).ThenBy(page => page.Id)
                .Select(page => new AreaPageNode(page, states[page.Id], Level(page.Id, depth + 1), depth))
                .ToList();

        // A cycle in stored data can't be reached from the top level, so it isn't shown.
        return Level(null, 0);
    }

    /// <summary>Every node of an Area's tree, parents before their children, in display order.</summary>
    public static IEnumerable<AreaPageNode> Flatten(IEnumerable<AreaPageNode> nodes) =>
        nodes.SelectMany(node => Flatten(node.Children).Prepend(node));

    /// <summary>
    /// The live Areas a page is in, sorted by name, each with whether the page was added to it or is included by a
    /// page above it. Archived and deleted Areas are left out.
    /// </summary>
    public async Task<IReadOnlyList<PageArea>> ListAreasAsync(LibraryPage page, CancellationToken cancellationToken = default)
    {
        var pages = await store.ListAllAsync(cancellationToken);
        var entries = await store.ListAreaEntriesForPagesAsync(AncestorIdsOf(page.Id, pages).Append(page.Id).ToList(), cancellationToken);
        if (entries.Count == 0)
        {
            return [];
        }

        var states = AreaMembership.AreasOf(page.Id, pages, entries);
        return (await areas.ListAsync(cancellationToken))
            .Where(area => states.ContainsKey(area.Id))
            .OrderBy(area => area.Name, AreaService.NameOrder)
            .Select(area => new PageArea(area, states[area.Id]))
            .ToList();
    }

    /// <summary>
    /// The Areas that "this area" means on a page, for its task list embeds, the tasks made in it and its export:
    /// see <see cref="AreaContext"/>.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="openedFromAreaId">The Area the page is opened from, or null when opened from Pages or exported.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public async Task<IReadOnlyList<Area>> FindContextAreasAsync(LibraryPage page, Guid? openedFromAreaId = null, CancellationToken cancellationToken = default) =>
        AreaContext.Of(await ListAreasAsync(page, cancellationToken), openedFromAreaId);

    /// <summary>
    /// Adds a page to an Area, bringing the pages inside it. A page hidden in the Area is added instead. Adding a
    /// page already added does nothing, including when another add of it lands first.
    /// </summary>
    /// <exception cref="RuleException">The page or the Area isn't live.</exception>
    /// <exception cref="RecordConflictException">The page's entry in the Area was changed since; nothing was saved.</exception>
    public async Task AddToAreaAsync(LibraryPage page, Guid areaId, CancellationToken cancellationToken = default)
    {
        await CheckLiveAsync(page, areaId, cancellationToken);
        var entry = (await store.ListAreaEntriesAsync(areaId, cancellationToken)).FirstOrDefault(entry => entry.PageId == page.Id);
        try
        {
            switch (entry?.Kind)
            {
                case AreaPageKind.Added:
                    return;
                case AreaPageKind.Hidden:
                    entry.Kind = AreaPageKind.Added;
                    await store.SaveAreaEntriesAsync([], [entry], [], cancellationToken);
                    return;
                default:
                    await store.SaveAreaEntriesAsync([new AreaPageEntry { AreaId = areaId, PageId = page.Id, Kind = AreaPageKind.Added }], [], [], cancellationToken);
                    return;
            }
        }
        catch (RecordConflictException)
        {
            // Another add got there first, so the page is in the Area as wanted. Any other change is a real conflict.
            var now = (await store.ListAreaEntriesAsync(areaId, cancellationToken)).FirstOrDefault(stored => stored.PageId == page.Id);
            if (now?.Kind != AreaPageKind.Added)
            {
                throw;
            }
        }
    }

    /// <summary>
    /// Takes a page added to an Area out of it, with the pages it brought. Pages hidden inside it that nothing else
    /// brings into the Area are no longer hidden there, so adding it again brings them all. A page that wasn't
    /// added is left as it is: one inside another added page stays in the Area through it.
    /// </summary>
    /// <exception cref="RecordConflictException">An entry was changed since; nothing was saved.</exception>
    public async Task RemoveFromAreaAsync(LibraryPage page, Guid areaId, CancellationToken cancellationToken = default)
    {
        var entries = await store.ListAreaEntriesAsync(areaId, cancellationToken);
        if (entries.FirstOrDefault(entry => entry.PageId == page.Id && entry.Kind == AreaPageKind.Added) is not { } added)
        {
            return;
        }

        var pages = await store.ListAllAsync(cancellationToken);
        var remaining = entries.Where(entry => entry != added).ToList();
        var states = AreaMembership.StatesIn(pages, remaining);
        var inside = DescendantsOf(page.Id, pages).Select(descendant => descendant.Id).ToHashSet();
        var unneeded = remaining.Where(entry => entry.Kind == AreaPageKind.Hidden && inside.Contains(entry.PageId) && !states.ContainsKey(entry.PageId));
        await store.SaveAreaEntriesAsync([], [], [added, .. unneeded], cancellationToken);
    }

    /// <summary>
    /// Hides a page in an Area that a page above it brings it into, with the pages inside it, unless they are added
    /// themselves. Hiding a hidden page does nothing, including when another hide of it lands first.
    /// </summary>
    /// <exception cref="RuleException">The page isn't brought into the Area by a page above it, or isn't live, or the Area isn't.</exception>
    /// <exception cref="RecordConflictException">The page's entry in the Area was changed since; nothing was saved.</exception>
    public async Task HideInAreaAsync(LibraryPage page, Guid areaId, CancellationToken cancellationToken = default)
    {
        await CheckLiveAsync(page, areaId, cancellationToken);
        var state = await StateInAreaAsync(page, areaId, cancellationToken);
        switch (state)
        {
            case AreaPageState.Hidden:
                return;
            case AreaPageState.Added:
                throw new RuleException("This page was added to the area, so it can't be hidden there. Remove it from the area instead.");
            case AreaPageState.None:
                throw new RuleException("This page isn't in that area.");
            default:
                try
                {
                    await store.SaveAreaEntriesAsync([new AreaPageEntry { AreaId = areaId, PageId = page.Id, Kind = AreaPageKind.Hidden }], [], [], cancellationToken);
                }
                catch (RecordConflictException)
                {
                    // Another hide got there first, so the page is hidden as wanted. Any other change is a real conflict.
                    if (await StateInAreaAsync(page, areaId, cancellationToken) != AreaPageState.Hidden)
                    {
                        throw;
                    }
                }

                return;
        }
    }

    /// <summary>Shows a page hidden in an Area again, with the pages inside it. A page that isn't hidden is left as it is.</summary>
    /// <exception cref="RecordConflictException">The page's entry in the Area was changed since; nothing was saved.</exception>
    public async Task ShowInAreaAsync(LibraryPage page, Guid areaId, CancellationToken cancellationToken = default)
    {
        var entries = await store.ListAreaEntriesAsync(areaId, cancellationToken);
        if (entries.FirstOrDefault(entry => entry.PageId == page.Id && entry.Kind == AreaPageKind.Hidden) is { } hidden)
        {
            await store.SaveAreaEntriesAsync([], [], [hidden], cancellationToken);
        }
    }

    private async Task<AreaPageState> StateInAreaAsync(LibraryPage page, Guid areaId, CancellationToken cancellationToken) =>
        AreaMembership.StatesIn(await store.ListAllAsync(cancellationToken), await store.ListAreaEntriesAsync(areaId, cancellationToken)).GetValueOrDefault(page.Id);

    private async Task CheckLiveAsync(LibraryPage page, Guid areaId, CancellationToken cancellationToken)
    {
        if (await store.FindAsync(page.Id, cancellationToken) is not { IsArchived: false, IsDeleted: false })
        {
            throw new RuleException("This page has been archived or deleted.");
        }

        if ((await areas.ListAsync(cancellationToken)).All(area => area.Id != areaId))
        {
            throw new RuleException("That area no longer exists.");
        }
    }

    /// <summary>The IDs of the pages above a page, nearest first, archived and deleted ones too.</summary>
    private static IEnumerable<Guid> AncestorIdsOf(Guid id, IReadOnlyCollection<LibraryPage> pages)
    {
        var parents = pages.ToDictionary(page => page.Id, page => page.ParentId);
        var seen = new HashSet<Guid> { id };
        var current = parents.GetValueOrDefault(id);
        while (current is { } parentId && seen.Add(parentId))
        {
            yield return parentId;
            current = parents.GetValueOrDefault(parentId);
        }
    }
}
