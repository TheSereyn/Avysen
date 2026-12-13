using Avysen.Core.Records;

namespace Avysen.Core.Pages;

/// <summary>
/// A page added to an Area, or hidden in it (decision 0026). An added page brings every page inside it, at any
/// depth, unless one is hidden in that Area. A page has at most one entry in each Area. Entries are removed
/// outright when no longer wanted; they are never archived or deleted, and they stay while their page or Area is
/// archived or in the trash, so restoring either brings its pages back as they were.
/// </summary>
public sealed class AreaPageEntry : Record
{
    public Guid AreaId { get; set; }

    public Guid PageId { get; set; }

    public AreaPageKind Kind { get; set; }
}

/// <summary>What an <see cref="AreaPageEntry"/> does. Stored as these numbers; never renumber them.</summary>
public enum AreaPageKind
{
    /// <summary>The page is in the Area, with the pages inside it.</summary>
    Added = 0,

    /// <summary>The page, and the pages inside it, are left out of the Area its parent brings it into.</summary>
    Hidden = 1,
}

/// <summary>How a page is in an Area, worked out from the entries on it and the pages above it.</summary>
public enum AreaPageState
{
    /// <summary>Not in the Area.</summary>
    None,

    /// <summary>Added to the Area itself.</summary>
    Added,

    /// <summary>In the Area because a page above it was added.</summary>
    Included,

    /// <summary>Hidden in the Area, which a page above it brings it into.</summary>
    Hidden,

    /// <summary>Left out of the Area because a page above it is hidden there.</summary>
    InsideHidden,
}

/// <summary>An Area a page is in, and whether it was added to it or is included by a page above it.</summary>
public sealed record PageArea(Areas.Area Area, AreaPageState State);

/// <summary>A page in an Area's tree, how it is in the Area, and the Area's pages inside it, sorted by title.</summary>
public sealed record AreaPageNode(LibraryPage Page, AreaPageState State, IReadOnlyList<AreaPageNode> Children, int Depth)
{
    /// <summary>Whether the page shows in the Area: added, or inside an added page and not hidden.</summary>
    public bool IsShown => State is AreaPageState.Added or AreaPageState.Included;
}

/// <summary>
/// Works out how pages are in an Area from its entries. Each page takes the state of the nearest entry at or above
/// it, so an entry on a page decides for it and every page inside it, until another entry further down. A hidden
/// entry counts only where a page above brings the page into the Area. Membership follows the pages' parents
/// whether or not they are archived or deleted, so archiving, deleting or restoring a page never changes which
/// Areas the pages inside it are in.
/// </summary>
public static class AreaMembership
{
    /// <summary>The state in one Area of each page in <paramref name="pages"/> that is in it or hidden in it.</summary>
    /// <param name="pages">Every page, archived and deleted ones too, so that each page's parents are known.</param>
    /// <param name="entries">The Area's entries.</param>
    public static IReadOnlyDictionary<Guid, AreaPageState> StatesIn(IReadOnlyCollection<LibraryPage> pages, IEnumerable<AreaPageEntry> entries)
    {
        var parents = pages.ToDictionary(page => page.Id, page => page.ParentId);
        var kinds = entries.ToDictionary(entry => entry.PageId, entry => entry.Kind);
        var states = new Dictionary<Guid, AreaPageState>();
        foreach (var page in pages)
        {
            StateOf(page.Id, parents, kinds, states);
        }

        return states.Where(state => state.Value != AreaPageState.None).ToDictionary();
    }

    /// <summary>The Areas a page is in, by their IDs, each with whether it is added or included.</summary>
    /// <param name="pageId">The page.</param>
    /// <param name="pages">Every page, archived and deleted ones too, or at least the page and those above it.</param>
    /// <param name="entries">The entries on the page and those above it, in any Areas.</param>
    public static IReadOnlyDictionary<Guid, AreaPageState> AreasOf(Guid pageId, IReadOnlyCollection<LibraryPage> pages, IEnumerable<AreaPageEntry> entries)
    {
        var parents = pages.ToDictionary(page => page.Id, page => page.ParentId);
        var areas = new Dictionary<Guid, AreaPageState>();
        foreach (var area in entries.GroupBy(entry => entry.AreaId))
        {
            var kinds = area.ToDictionary(entry => entry.PageId, entry => entry.Kind);
            var state = StateOf(pageId, parents, kinds, []);
            if (state is AreaPageState.Added or AreaPageState.Included)
            {
                areas[area.Key] = state;
            }
        }

        return areas;
    }

    /// <summary>The state a page takes from its parent's state and its own entry, if it has one.</summary>
    public static AreaPageState Combine(AreaPageState parent, AreaPageKind? entry) => entry switch
    {
        AreaPageKind.Added => AreaPageState.Added,
        AreaPageKind.Hidden => parent == AreaPageState.None ? AreaPageState.None : AreaPageState.Hidden,
        _ => parent switch
        {
            AreaPageState.Added or AreaPageState.Included => AreaPageState.Included,
            AreaPageState.Hidden or AreaPageState.InsideHidden => AreaPageState.InsideHidden,
            _ => AreaPageState.None,
        },
    };

    private static AreaPageState StateOf(
        Guid pageId, Dictionary<Guid, Guid?> parents, Dictionary<Guid, AreaPageKind> kinds, Dictionary<Guid, AreaPageState> known)
    {
        // The page and those above it whose state isn't known yet, nearest first.
        var chain = new List<Guid>();
        var onChain = new HashSet<Guid>();
        Guid? current = pageId;
        var above = AreaPageState.None;
        while (current is { } id)
        {
            if (known.TryGetValue(id, out var state))
            {
                above = state;
                break;
            }

            // A cycle in stored data must not loop forever: the page that closes it is treated as top level.
            if (!onChain.Add(id))
            {
                break;
            }

            chain.Add(id);
            current = parents.GetValueOrDefault(id);
        }

        for (var i = chain.Count - 1; i >= 0; i--)
        {
            above = Combine(above, kinds.TryGetValue(chain[i], out var kind) ? kind : null);
            known[chain[i]] = above;
        }

        return known[pageId];
    }
}
