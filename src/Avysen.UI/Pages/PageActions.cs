using Avysen.Core.Export;
using Avysen.Core.Pages;
using Avysen.Core.Records;
using Avysen.UI.Toasts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Avysen.UI.Pages;

/// <summary>A page dialog to show, and where focus goes when it closes.</summary>
public sealed record PageDialogRequest(LibraryPage Page, Func<ValueTask>? ReturnFocus);

/// <summary>
/// What can be done to a page from its row in the page tree. Its dialog is shown by the layout, outside what a dialog
/// makes inert, and the changes that can be undone say so in a toast. A change tells whatever shows pages to read them again.
/// </summary>
public sealed class PageActions(PageService pages, PageExportService export, ToastService toasts, NavigationManager navigation, IJSRuntime js, ILogger<PageActions> logger)
{
    private Guid? _openPageId;
    private Guid? _newPageId;
    private Func<Task<bool>>? _saveOpenPage;

    /// <summary>The Move to… dialog to show, if one is open.</summary>
    public PageDialogRequest? Current { get; private set; }

    /// <summary>Raised when the dialog opens or closes.</summary>
    public event Action? Changed;

    /// <summary>Raised when a page was made, moved, archived, deleted or brought back, so what shows pages can read them again.</summary>
    public event Action? PagesChanged;

    /// <summary>
    /// Raised when the open page's own details were saved: its title, width or template. What shows other pages, such as an
    /// Area's margin, reads them again so its rows act on the page as it is now. The page itself already has the change.
    /// </summary>
    public event Action? OpenPageSaved;

    /// <summary>Says that the open page's details were saved.</summary>
    public void OpenPageWasSaved() => OpenPageSaved?.Invoke();

    /// <summary>Tells the actions which page is open, and how to save what's been typed in it, which exporting it waits for.</summary>
    public void SetOpenPage(Guid? id, Func<Task<bool>>? save) => (_openPageId, _saveOpenPage) = (id, save);

    public void MoveTo(LibraryPage page, Func<ValueTask>? returnFocus = null)
    {
        Current = new PageDialogRequest(page, returnFocus);
        Changed?.Invoke();
    }

    public void Close()
    {
        Current = null;
        Changed?.Invoke();
    }

    /// <summary>
    /// Makes a page with no title yet, inside <paramref name="parentId"/> if given, and opens it, from <paramref name="areaId"/>
    /// if the page it's inside is open there. The page asks to be named with <see cref="TakeNewPage"/>.
    /// </summary>
    public async Task NewPageAsync(Guid? parentId, Guid? areaId = null)
    {
        LibraryPage page;
        try
        {
            page = await pages.CreateAsync("", parentId);
        }
        catch (RuleException exception)
        {
            toasts.Show(exception.Message);
            PagesChanged?.Invoke();
            return;
        }

        _newPageId = page.Id;
        PagesChanged?.Invoke();
        navigation.NavigateTo(areaId is { } area ? $"areas/{area}/pages/{page.Id}" : $"pages/{page.Id}");
    }

    /// <summary>Whether this is the page just made from a row, which the screen showing it puts the cursor in the title of. It says so once.</summary>
    public bool TakeNewPage(Guid id)
    {
        if (_newPageId != id)
        {
            return false;
        }

        _newPageId = null;
        return true;
    }

    /// <summary>
    /// Moves a page, such as when it's dragged onto another. A move that isn't allowed, such as into a page beneath it,
    /// says why in a toast.
    /// </summary>
    public async Task MoveAsync(LibraryPage page, Guid? parentId)
    {
        try
        {
            await pages.MoveAsync(page, parentId);
        }
        catch (RuleException exception)
        {
            toasts.Show(exception.Message);
        }
        catch (RecordConflictException)
        {
            toasts.Show($"“{page.DisplayTitle}” was changed somewhere else, so it wasn't moved.");
        }

        PagesChanged?.Invoke();
    }

    /// <summary>Archives the page and the pages inside it at once, with a toast to undo it.</summary>
    public Task ArchiveAsync(LibraryPage page) => OfferUndoAsync(page, pages.ArchiveAsync, "archived", "unarchived", "archived");

    /// <summary>Moves the page and the pages inside it to the trash at once, with a toast to undo it.</summary>
    public Task DeleteAsync(LibraryPage page) => OfferUndoAsync(page, pages.DeleteAsync, "moved to the trash", "restored", "deleted");

    /// <summary>
    /// Saves the page if it's the one open, then exports it to Markdown in a folder chosen with the system's chooser.
    /// Without the desktop app there is no chooser, so it goes in the data directory's exports folder, and the toast says where.
    /// </summary>
    public async Task ExportAsync(LibraryPage page)
    {
        if (_openPageId == page.Id && _saveOpenPage is not null && !await _saveOpenPage())
        {
            logger.LogWarning("A page wasn't exported, because the changes made in it weren't saved.");
            toasts.Show($"“{page.DisplayTitle}” has changes that aren't saved, so it wasn't exported.");
            return;
        }

        string? folder;
        try
        {
            folder = await js.InvokeAsync<string?>("avysen.chooseFolder", "export");
            if (folder is null)
            {
                return;
            }
        }
        catch (JSException)
        {
            folder = null;
        }

        try
        {
            var path = await export.ExportAsync(page, folder);
            toasts.Show(folder is null ? $"Exported to {path}, in Avysen's data folder." : $"Exported to {path}.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The folder's path isn't logged: it can be personal. Whatever went wrong, the user is told.
            logger.LogWarning("A page couldn't be exported: {Failure}", exception.GetType().Name);
            toasts.Show($"“{page.DisplayTitle}” couldn't be exported. Choose another folder, or try again.");
        }
    }

    private async Task OfferUndoAsync(LibraryPage page, Func<LibraryPage, CancellationToken, Task<PageUndo>> action, string done, string undone, string notDone)
    {
        var title = page.DisplayTitle;
        PageUndo undo;
        try
        {
            undo = await action(page, CancellationToken.None);
        }
        catch (RecordConflictException)
        {
            toasts.Show($"“{title}” was changed somewhere else, so it wasn't {notDone}.");
            PagesChanged?.Invoke();
            return;
        }

        // A page that's gone can't stay open.
        if (navigation.ToBaseRelativePath(navigation.Uri).Split('/') is ["pages", var id] && Guid.TryParse(id, out var open) && undo.Pages.Any(changed => changed.Id == open))
        {
            navigation.NavigateTo("pages");
        }

        PagesChanged?.Invoke();
        var inside = undo.Pages.Count - 1;
        var what = inside == 0 ? $"“{title}”" : $"“{title}” and the {inside} page{(inside == 1 ? "" : "s")} inside it";
        toasts.Show($"{what} {done}", "Undo", async () =>
        {
            try
            {
                await pages.UndoAsync(undo);
                PagesChanged?.Invoke();
            }
            catch (RecordConflictException)
            {
                toasts.Show($"“{title}” was changed somewhere else, so it wasn't {undone}.");
            }
        });
    }
}
