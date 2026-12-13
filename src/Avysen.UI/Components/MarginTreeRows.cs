namespace Avysen.UI.Components;

/// <summary>Turns a tree of items into the rows to draw, as one flat list, in the order they read down the screen.</summary>
internal static class MarginTreeRows
{
    /// <param name="items">Every item, parents and children in any order.</param>
    /// <param name="collapsed">The items whose children are hidden.</param>
    /// <param name="openId">The item that is open, which gets a marker on the line, as do the items it's inside.</param>
    public static List<MarginTreeRow> Flatten(IReadOnlyList<MarginTreeItem> items, IReadOnlySet<Guid> collapsed, Guid? openId)
    {
        var ids = items.Select(item => item.Id).ToHashSet();
        var children = items.ToLookup(item => item.ParentId is { } parent && ids.Contains(parent) && parent != item.Id ? parent : (Guid?)null);
        var inside = ItemsContaining(items, openId);
        var rows = new List<MarginTreeRow>(items.Count);

        // Depth first without recursion, so a tree can be as deep as it likes. Each entry is the siblings still to draw.
        var pending = new Stack<(IEnumerator<MarginTreeItem> Siblings, int Level, int Count, int Position)>();
        pending.Push((children[null].GetEnumerator(), 1, children[null].Count(), 0));
        var seen = new HashSet<Guid>();
        while (pending.Count > 0)
        {
            var (siblings, level, count, position) = pending.Pop();
            if (!siblings.MoveNext())
            {
                continue;
            }

            pending.Push((siblings, level, count, position + 1));
            var item = siblings.Current;
            if (!seen.Add(item.Id))
            {
                continue;
            }

            var held = children[item.Id].ToList();
            var expanded = held.Count > 0 && !collapsed.Contains(item.Id);
            rows.Add(new MarginTreeRow(item, level, position + 1, count, held.Count > 0, expanded, MarkerFor(item.Id, openId, inside, expanded)));
            if (expanded)
            {
                pending.Push((held.GetEnumerator(), level + 1, held.Count, 0));
            }
        }

        return rows;
    }

    private static MarginTreeMarker MarkerFor(Guid id, Guid? openId, HashSet<Guid> inside, bool expanded)
    {
        if (id == openId)
        {
            return MarginTreeMarker.Open;
        }

        if (!inside.Contains(id))
        {
            return MarginTreeMarker.None;
        }

        // The open item is somewhere under a collapsed one, so the collapsed one carries both dots.
        return expanded ? MarginTreeMarker.Inside : MarginTreeMarker.InsideAndOpen;
    }

    /// <summary>The items the open one is inside, at any level. None if it isn't one of the items.</summary>
    private static HashSet<Guid> ItemsContaining(IReadOnlyList<MarginTreeItem> items, Guid? openId)
    {
        var found = new HashSet<Guid>();
        if (openId is not { } open)
        {
            return found;
        }

        var byId = items.GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First());
        var current = byId.GetValueOrDefault(open);
        var visited = new HashSet<Guid>();
        while (current?.ParentId is { } parent && visited.Add(parent))
        {
            found.Add(parent);
            current = byId.GetValueOrDefault(parent);
        }

        return found;
    }
}
