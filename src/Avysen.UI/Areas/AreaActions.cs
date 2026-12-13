using Avysen.Core.Areas;
using Avysen.Core.Records;
using Avysen.UI.Tasks;
using Avysen.UI.Toasts;
using Microsoft.AspNetCore.Components;

namespace Avysen.UI.Areas;

/// <summary>Which dialog about an area is open.</summary>
public enum AreaDialogKind
{
    /// <summary>A new area, perhaps inside another.</summary>
    New,

    /// <summary>An area's name, colour and parent.</summary>
    Settings,

    /// <summary>Choosing a new parent for an area.</summary>
    Move,
}

/// <summary>An area dialog to show, and where focus goes when it closes.</summary>
public sealed record AreaDialogRequest(AreaDialogKind Kind, Area? Area, Guid? ParentId, Func<ValueTask>? ReturnFocus);

/// <summary>
/// What can be done to an area from the sidebar and the Areas page. Its dialogs are shown by the layout, outside
/// what a dialog makes inert, and the changes that can be undone say so in a toast.
/// </summary>
public sealed class AreaActions(AreaService areas, AreaTreeState tree, TaskChanges changes, ToastService toasts, NavigationManager navigation)
{
    public AreaDialogRequest? Current { get; private set; }

    public event Action? Changed;

    /// <summary>Opens the dialog for a new area, inside <paramref name="parentId"/> if given.</summary>
    public void NewArea(Guid? parentId = null, Func<ValueTask>? returnFocus = null) =>
        Open(new AreaDialogRequest(AreaDialogKind.New, null, parentId, returnFocus));

    public void Settings(Area area, Func<ValueTask>? returnFocus = null) =>
        Open(new AreaDialogRequest(AreaDialogKind.Settings, area, null, returnFocus));

    public void MoveTo(Area area, Func<ValueTask>? returnFocus = null) =>
        Open(new AreaDialogRequest(AreaDialogKind.Move, area, null, returnFocus));

    public void Close() => Open(null);

    /// <summary>
    /// Moves an area, such as when it's dragged onto another. A move that isn't allowed, such as into one of its own
    /// sub-areas, says why in a toast.
    /// </summary>
    public async Task MoveAsync(Area area, Guid? parentId)
    {
        try
        {
            await areas.MoveAsync(area, parentId);
            await tree.ReloadAsync();
            await changes.NotifyAsync();
        }
        catch (RuleException exception)
        {
            toasts.Show(exception.Message);
        }
        catch (RecordConflictException)
        {
            await tree.ReloadAsync();
            toasts.Show($"“{area.Name}” was changed somewhere else, so it wasn't moved.");
        }
    }

    public Task ArchiveAsync(Area area) =>
        OfferUndoAsync(area, areas.ArchiveAsync, "archived", "unarchived", "archived");

    /// <summary>Moves the area and its sub-areas to the trash at once, with a toast to undo it.</summary>
    public Task DeleteAsync(Area area) =>
        OfferUndoAsync(area, areas.DeleteAsync, "moved to the trash", "restored", "deleted");

    private async Task OfferUndoAsync(Area area, Func<Area, CancellationToken, Task<AreaUndo>> action, string done, string undone, string notDone)
    {
        var name = area.Name;
        var inside = tree.Find(area.Id) is { } node ? AreaService.Flatten([node]).Select(n => n.Area.Id).ToHashSet() : [area.Id];
        AreaUndo undo;
        try
        {
            undo = await action(area, CancellationToken.None);
        }
        catch (RecordConflictException)
        {
            await tree.ReloadAsync();
            toasts.Show($"“{name}” was changed somewhere else, so it wasn't {notDone}.");
            return;
        }

        // An area that's gone can't stay open.
        if (navigation.ToBaseRelativePath(navigation.Uri).Split('/') is ["areas", var id] && Guid.TryParse(id, out var open) && inside.Contains(open))
        {
            navigation.NavigateTo("areas");
        }

        await tree.ReloadAsync();
        await changes.NotifyAsync();
        toasts.Show($"“{name}” {done}", "Undo", async () =>
        {
            try
            {
                await areas.UndoAsync(undo);
                await tree.ReloadAsync();
                await changes.NotifyAsync();
            }
            catch (RecordConflictException)
            {
                toasts.Show($"“{name}” was changed somewhere else, so it wasn't {undone}.");
            }
        });
    }

    private void Open(AreaDialogRequest? request)
    {
        Current = request;
        Changed?.Invoke();
    }
}
