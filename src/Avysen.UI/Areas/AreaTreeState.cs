using Avysen.Core.Areas;

namespace Avysen.UI.Areas;

/// <summary>
/// The area tree for one circuit, shared by the sidebar and the Area pages so a change made on one
/// shows on the others at once.
/// </summary>
public sealed class AreaTreeState(AreaService areas)
{
    private Task? _loading;

    public IReadOnlyList<AreaNode> Tree { get; private set; } = [];

    public event Action? Changed;

    /// <summary>Loads the tree the first time it is needed.</summary>
    public Task EnsureLoadedAsync() => _loading ??= ReloadAsync();

    /// <summary>Reads the tree again, after a change, and tells everything showing it.</summary>
    public async Task ReloadAsync()
    {
        Tree = await areas.GetTreeAsync();
        _loading = Task.CompletedTask;
        Changed?.Invoke();
    }

    public AreaNode? Find(Guid id) => AreaService.Flatten(Tree).FirstOrDefault(node => node.Area.Id == id);

    /// <summary>The areas from the top level down to the parent of <paramref name="id"/>.</summary>
    public IReadOnlyList<Area> AncestorsOf(Guid id)
    {
        var byId = AreaService.Flatten(Tree).ToDictionary(node => node.Area.Id, node => node.Area);
        var ancestors = new List<Area>();
        var current = byId.GetValueOrDefault(id)?.ParentId;
        while (current is { } parentId && byId.TryGetValue(parentId, out var parent) && ancestors.Count < byId.Count)
        {
            ancestors.Insert(0, parent);
            current = parent.ParentId;
        }

        return ancestors;
    }
}
