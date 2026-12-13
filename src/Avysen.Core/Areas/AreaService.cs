using System.Globalization;
using Avysen.Core.Records;

namespace Avysen.Core.Areas;

/// <summary>Creates, renames, colours, nests, moves, archives and deletes Areas.</summary>
public sealed class AreaService(IAreaStore store, TimeProvider timeProvider)
{
    /// <summary>Sorts names as people expect: case-insensitive, and "Area 2" before "Area 10".</summary>
    public static StringComparer NameOrder { get; } =
        StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    /// <summary>Every live area as a tree, each level sorted by name.</summary>
    public async Task<IReadOnlyList<AreaNode>> GetTreeAsync(CancellationToken cancellationToken = default) =>
        BuildTree(await store.ListAsync(cancellationToken));

    /// <summary>The area with this ID, even if it is archived or deleted, such as to name a task's hidden area.</summary>
    public Task<Area?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        store.FindAsync(id, cancellationToken);

    /// <summary>Creates an area, in the colour given or else the one the fewest areas have.</summary>
    public async Task<Area> CreateAsync(string name, Guid? parentId = null, AreaColour? colour = null, CancellationToken cancellationToken = default)
    {
        var areas = await store.ListAsync(cancellationToken);
        if (parentId is { } parent && areas.All(area => area.Id != parent))
        {
            throw new RuleException("The parent area no longer exists.");
        }

        var created = new Area { Name = ValidName(name), ParentId = parentId, Colour = colour ?? SuggestColour(areas) };
        await store.AddAsync(created, cancellationToken);
        return created;
    }

    public async Task RenameAsync(Area area, string name, CancellationToken cancellationToken = default)
    {
        var validName = ValidName(name);
        var previous = area.Name;
        area.Name = validName;
        await SaveOrRevertAsync([area], () => area.Name = previous, cancellationToken);
    }

    public async Task SetColourAsync(Area area, AreaColour colour, CancellationToken cancellationToken = default)
    {
        var previous = area.Colour;
        area.Colour = colour;
        await SaveOrRevertAsync([area], () => area.Colour = previous, cancellationToken);
    }

    /// <summary>Changes an area's name, colour and parent together, in one save: all of it happens or none.</summary>
    /// <exception cref="RuleException">The name is empty or too long, or the new parent is the area or one of its sub-areas.</exception>
    public async Task UpdateAsync(Area area, string name, AreaColour colour, Guid? parentId, CancellationToken cancellationToken = default)
    {
        var validName = ValidName(name);
        if (parentId != area.ParentId)
        {
            await CheckMoveAsync(area, parentId, cancellationToken);
        }

        var previous = (area.Name, area.Colour, area.ParentId);
        (area.Name, area.Colour, area.ParentId) = (validName, colour, parentId);
        await SaveOrRevertAsync([area], () => (area.Name, area.Colour, area.ParentId) = previous, cancellationToken);
    }

    /// <summary>Moves an area, with its sub-areas, under another area or to the top level.</summary>
    /// <exception cref="RuleException">The new parent is the area itself or one of its sub-areas.</exception>
    public async Task MoveAsync(Area area, Guid? newParentId, CancellationToken cancellationToken = default)
    {
        await CheckMoveAsync(area, newParentId, cancellationToken);

        var previous = area.ParentId;
        area.ParentId = newParentId;
        await SaveOrRevertAsync([area], () => area.ParentId = previous, cancellationToken);
    }

    private async Task CheckMoveAsync(Area area, Guid? newParentId, CancellationToken cancellationToken)
    {
        if (newParentId is { } parentId)
        {
            var areas = await store.ListAsync(cancellationToken);
            if (areas.All(candidate => candidate.Id != parentId))
            {
                throw new RuleException("The area to move it into no longer exists.");
            }

            if (parentId == area.Id || DescendantsOf(area.Id, areas).Any(descendant => descendant.Id == parentId))
            {
                throw new RuleException("An area can't be moved into itself or one of its own sub-areas.");
            }
        }
    }

    /// <summary>The areas <paramref name="area"/> could move into: every area except itself and its sub-areas.</summary>
    public async Task<IReadOnlyList<AreaNode>> GetMoveTargetsAsync(Area area, CancellationToken cancellationToken = default)
    {
        var areas = await store.ListAsync(cancellationToken);
        var excluded = DescendantsOf(area.Id, areas).Select(descendant => descendant.Id).Append(area.Id).ToHashSet();
        return Flatten(BuildTree(areas)).Where(node => !excluded.Contains(node.Area.Id)).ToList();
    }

    /// <summary>Archives an area and its sub-areas, returning how to undo it.</summary>
    public async Task<AreaUndo> ArchiveAsync(Area area, CancellationToken cancellationToken = default) =>
        AreaUndo.Of(AreaUndo.Action.Archive, await ChangeSubtreeAsync(area, subtreeArea => subtreeArea.IsArchived = true, cancellationToken));

    /// <summary>Moves an area and its sub-areas to the trash, returning how to undo it.</summary>
    public async Task<AreaUndo> DeleteAsync(Area area, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        return AreaUndo.Of(AreaUndo.Action.Delete, await ChangeSubtreeAsync(area, subtreeArea => subtreeArea.DeletedAt = now, cancellationToken));
    }

    /// <summary>
    /// Unarchives or restores exactly the areas an archive or delete changed, in one transaction.
    /// Sub-areas that were archived or deleted before stay as they were.
    /// </summary>
    /// <exception cref="RecordConflictException">One of them was changed since; nothing was saved.</exception>
    public async Task UndoAsync(AreaUndo undo, CancellationToken cancellationToken = default)
    {
        var areas = undo.Areas.Select(AreaUndo.Copy).ToList();
        foreach (var area in areas)
        {
            if (undo.Kind == AreaUndo.Action.Archive)
            {
                area.IsArchived = false;
            }
            else
            {
                area.DeletedAt = null;
            }
        }

        await store.UpdateAsync(areas, cancellationToken);
    }

    /// <summary>The sub-areas, at every depth, of the area with <paramref name="id"/>.</summary>
    public static IEnumerable<Area> DescendantsOf(Guid id, IReadOnlyCollection<Area> areas)
    {
        var children = areas.ToLookup(area => area.ParentId);
        var pending = new Stack<Guid>([id]);
        var seen = new HashSet<Guid> { id };
        while (pending.TryPop(out var current))
        {
            foreach (var child in children[current])
            {
                // A cycle in stored data must not loop forever.
                if (seen.Add(child.Id))
                {
                    pending.Push(child.Id);
                    yield return child;
                }
            }
        }
    }

    /// <summary>Every node of a tree, parents before their children, in display order.</summary>
    public static IEnumerable<AreaNode> Flatten(IEnumerable<AreaNode> nodes) =>
        nodes.SelectMany(node => Flatten(node.Children).Prepend(node));

    /// <summary>Changes an area and its live sub-areas in one save, returning them as saved.</summary>
    private async Task<IReadOnlyList<Area>> ChangeSubtreeAsync(Area area, Action<Area> change, CancellationToken cancellationToken)
    {
        var areas = await store.ListAsync(cancellationToken);
        // The caller's copy carries the revision the user saw, so a stale one still conflicts.
        var subtree = DescendantsOf(area.Id, areas).Prepend(area).ToList();
        var (wasArchived, wasDeletedAt) = (area.IsArchived, area.DeletedAt);
        foreach (var subtreeArea in subtree)
        {
            change(subtreeArea);
        }

        await SaveOrRevertAsync(subtree, () => (area.IsArchived, area.DeletedAt) = (wasArchived, wasDeletedAt), cancellationToken);
        return subtree;
    }

    private async Task SaveOrRevertAsync(IReadOnlyCollection<Area> areas, Action revert, CancellationToken cancellationToken)
    {
        try
        {
            await store.UpdateAsync(areas, cancellationToken);
        }
        catch
        {
            revert();
            throw;
        }
    }

    private static IReadOnlyList<AreaNode> BuildTree(IReadOnlyCollection<Area> areas)
    {
        var ids = areas.Select(area => area.Id).ToHashSet();
        // An area whose parent isn't live is shown at the top level rather than lost.
        var children = areas.ToLookup(area => area.ParentId is { } parent && ids.Contains(parent) ? area.ParentId : null);
        var onPath = new HashSet<Guid>();

        IReadOnlyList<AreaNode> Level(Guid? parentId, int depth) =>
            children[parentId]
                .OrderBy(area => area.Name, NameOrder)
                .Where(area => onPath.Add(area.Id))
                .Select(area =>
                {
                    var node = new AreaNode(area, Level(area.Id, depth + 1), depth);
                    onPath.Remove(area.Id);
                    return node;
                })
                .ToList();

        return Level(null, 0);
    }

    /// <summary>The colour the fewest of the areas have; the first of them in order, if several. New areas start with it.</summary>
    public static AreaColour SuggestColour(IReadOnlyCollection<Area> areas) =>
        Enum.GetValues<AreaColour>().MinBy(colour => areas.Count(area => area.Colour == colour));

    private static string ValidName(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            throw new RuleException("An area needs a name.");
        }

        if (trimmed.Length > Area.NameMaxLength)
        {
            throw new RuleException($"An area's name can be at most {Area.NameMaxLength} characters.");
        }

        return trimmed;
    }
}
