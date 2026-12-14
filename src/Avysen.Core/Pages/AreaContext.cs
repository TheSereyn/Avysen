using Avysen.Core.Areas;

namespace Avysen.Core.Pages;

/// <summary>
/// What "this area" means on a page (decision 0026): the Area the page is opened from, so the same page shows each
/// Area its own tasks, or all of the page's Areas when it is opened from Pages. It decides which tasks a task list
/// embed set to this area lists, which Area "Create task here" makes the task in and what the Markdown export lists.
/// </summary>
public static class AreaContext
{
    /// <summary>
    /// The Areas a page's context is, in the order given. The Area it is opened from, if the page is in it. Otherwise,
    /// such as from Pages, or from an Area the page isn't in, all of the page's Areas. None if the page is in none.
    /// </summary>
    /// <param name="pageAreas">The page's Areas, as <see cref="PageService.ListAreasAsync"/> gives them: by name.</param>
    /// <param name="openedFromAreaId">The Area the page is opened from, or null when opened from Pages.</param>
    public static IReadOnlyList<Area> Of(IReadOnlyList<PageArea> pageAreas, Guid? openedFromAreaId = null)
    {
        if (openedFromAreaId is { } openedFrom && pageAreas.FirstOrDefault(pageArea => pageArea.Area.Id == openedFrom) is { } opened)
        {
            return [opened.Area];
        }

        return [.. pageAreas.Select(pageArea => pageArea.Area)];
    }
}
