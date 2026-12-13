using Avysen.Core.Areas;
using Avysen.Core.Pages;
using Avysen.Core.Records;
using Avysen.UI.Pages;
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

    /// <summary>Choosing the pages to add to an area.</summary>
    AddPages,

    /// <summary>Choosing a new parent for an area.</summary>
    Move,
}

/// <summary>An area dialog to show, and where focus goes when it closes.</summary>
public sealed record AreaDialogRequest(AreaDialogKind Kind, Area? Area, Guid? ParentId, Func<ValueTask>? ReturnFocus);

/// <summary>
/// What can be done to an area from the sidebar, the Areas page and its own margin, and to the pages in it. Its
/// dialogs are shown by the layout, outside what a dialog makes inert, and the changes that can be undone say so in a toast.
/// </summary>
public sealed class AreaActions(AreaService areas, PageService pages, AreaTreeState tree, TaskChanges changes, ToastService toasts, NavigationManager navigation)
{
    public AreaDialogRequest? Current { get; private set; }

    public event Action? Changed;

    /// <summary>Raised when pages were added to an area, removed, hidden or shown there, so what shows an area's pages can read them again.</summary>
    public event Action? PagesChanged;

    /// <summary>Opens the dialog for a new area, inside <paramref name="parentId"/> if given.</summary>
    public void NewArea(Guid? parentId = null, Func<ValueTask>? returnFocus = null) =>
        Open(new AreaDialogRequest(AreaDialogKind.New, null, parentId, returnFocus));

    public void Settings(Area area, Func<ValueTask>? returnFocus = null) =>
        Open(new AreaDialogRequest(AreaDialogKind.Settings, area, null, returnFocus));

    /// <summary>Opens the dialog that adds pages to an area.</summary>
    public void AddPages(Area area, Func<ValueTask>? returnFocus = null) =>
        Open(new AreaDialogRequest(AreaDialogKind.AddPages, area, null, returnFocus));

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

    /// <summary>
    /// Adds a page, with the pages inside it, to an area. Says why in a toast if it can't be, such as when the page
    /// has been deleted somewhere else.
    /// </summary>
    public Task AddPageAsync(LibraryPage page, Guid areaId) =>
        ChangePagesAsync(page, () => pages.AddToAreaAsync(page, areaId), "wasn't added");

    /// <summary>Takes a page added to an area out of it, with the pages it brought.</summary>
    public Task RemovePageAsync(LibraryPage page, Guid areaId) =>
        ChangePagesAsync(page, () => pages.RemoveFromAreaAsync(page, areaId), "wasn't removed");

    /// <summary>Hides a page, and the pages inside it, in an area that a page above it brings it into.</summary>
    public Task HidePageAsync(LibraryPage page, Guid areaId) =>
        ChangePagesAsync(page, () => pages.HideInAreaAsync(page, areaId), "wasn't hidden");

    /// <summary>Shows a page hidden in an area again, with the pages inside it.</summary>
    public Task ShowPageAsync(LibraryPage page, Guid areaId) =>
        ChangePagesAsync(page, () => pages.ShowInAreaAsync(page, areaId), "wasn't shown");

    /// <summary>
    /// Makes an untitled page inside <paramref name="parent"/> and opens it from the area, since a page inside one the area
    /// holds is in the area too.
    /// </summary>
    public async Task NewPageInsideAsync(LibraryPage parent, Guid areaId)
    {
        try
        {
            var page = await pages.CreateAsync(PageActions.UntitledTitle, parent.Id);
            PagesChanged?.Invoke();
            navigation.NavigateTo($"areas/{areaId}/pages/{page.Id}");
        }
        catch (RuleException exception)
        {
            toasts.Show(exception.Message);
            PagesChanged?.Invoke();
        }
    }

    private async Task ChangePagesAsync(LibraryPage page, Func<Task> action, string notDone)
    {
        try
        {
            await action();
        }
        catch (RuleException exception)
        {
            toasts.Show(exception.Message);
        }
        catch (RecordConflictException)
        {
            toasts.Show($"“{page.Title}” was changed somewhere else, so it {notDone}.");
        }

        PagesChanged?.Invoke();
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
        if (navigation.ToBaseRelativePath(navigation.Uri).Split('/') is ["areas", var id, ..] && Guid.TryParse(id, out var open) && inside.Contains(open))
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
