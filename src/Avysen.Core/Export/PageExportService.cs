using System.Globalization;
using Avysen.Core.Areas;
using Avysen.Core.Attachments;
using Avysen.Core.Pages;
using Avysen.Core.Tasks;
using Avysen.Core.Time;

namespace Avysen.Core.Export;

/// <summary>
/// Exports a page to a Markdown file, with its attachments in a folder beside it named after the file. Nothing
/// already in the folder is replaced: a name in use gets a number. The attachments are written first and the
/// Markdown last, so a file that's there is whole.
/// </summary>
public sealed class PageExportService(
    PageService pages,
    TaskService tasks,
    AreaService areas,
    AttachmentService attachments,
    IExportStore store,
    UserClock clock)
{
    /// <summary>Where an export goes when no folder is chosen.</summary>
    public string DefaultFolder => store.DefaultFolder;

    /// <summary>Exports the page's saved content and gives the Markdown file's path.</summary>
    /// <param name="page">The page to export.</param>
    /// <param name="folder">The folder to export into, or null for <see cref="DefaultFolder"/>.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="IOException">The folder can't be written to.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be written to.</exception>
    /// <exception cref="InvalidDocumentException">The page's content can't be read.</exception>
    public async Task<string> ExportAsync(LibraryPage page, string? folder, CancellationToken cancellationToken = default)
    {
        folder ??= store.DefaultFolder;
        var document = PageService.ReadContent(await pages.GetContentAsync(page, cancellationToken));
        var nodes = Descendants(document).ToList();

        var name = ExportNames.Free(ExportNames.ForFile(page.DisplayTitle), candidate =>
            store.Exists(Path.Combine(folder, candidate + ".md")) || store.Exists(Path.Combine(folder, FilesFolder(candidate))));
        var sources = new MarkdownSources
        {
            Title = page.DisplayTitle,
            Date = clock.Today,
            Files = await ExportFilesAsync(nodes, folder, FilesFolder(name), cancellationToken),
            LinkTexts = await LinkTextsAsync(nodes, cancellationToken),
            Tasks = await TasksAsync(nodes, cancellationToken),
            TaskLists = await TaskListsAsync(nodes, [.. (await pages.FindContextAreasAsync(page, cancellationToken: cancellationToken)).Select(area => area.Id)], cancellationToken),
        };

        var path = Path.Combine(folder, name + ".md");
        await store.WriteTextAsync(path, MarkdownWriter.Write(document, sources), cancellationToken);
        return path;
    }

    /// <summary>The folder beside an exported file that holds its attachments.</summary>
    public static string FilesFolder(string name) => name + " files";

    private static IEnumerable<DocumentNode> Descendants(DocumentNode node) =>
        (node.Content ?? []).SelectMany(child => Descendants(child).Prepend(child));

    private static string? Attr(DocumentNode node, string name) =>
        node.Attrs?.GetValueOrDefault(name) is { ValueKind: System.Text.Json.JsonValueKind.String } value ? value.GetString() : null;

    private static IEnumerable<Guid> IdsOf(IEnumerable<DocumentNode> nodes, string attribute, params string[] types) =>
        nodes.Where(node => types.Contains(node.Type))
            .Select(node => Guid.TryParse(Attr(node, attribute), out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .Distinct();

    /// <summary>Copies each attachment the page shows, once, under a name unique in its folder. One whose file is missing is left out.</summary>
    private async Task<Dictionary<Guid, string>> ExportFilesAsync(List<DocumentNode> nodes, string folder, string filesFolder, CancellationToken cancellationToken)
    {
        var files = new Dictionary<Guid, string>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in IdsOf(nodes, "id", "image", "attachment"))
        {
            var attachment = await attachments.FindAsync(id, cancellationToken);
            if (attachment is null)
            {
                continue;
            }

            await using var content = attachments.OpenRead(attachment);
            if (content is null)
            {
                continue;
            }

            var fileName = ExportNames.Unique(ExportNames.ForFile(attachment.Name), used);
            await store.CopyAsync(content, Path.Combine(folder, filesFolder, fileName), cancellationToken);
            files[id] = $"{filesFolder}/{fileName}";
        }

        return files;
    }

    private async Task<Dictionary<(RecordKind Kind, Guid Id), string>> LinkTextsAsync(List<DocumentNode> nodes, CancellationToken cancellationToken)
    {
        var links = nodes.Where(node => node.Type == "recordLink")
            .Select(node => (Kind: Attr(node, "kind") == "area" ? RecordKind.Area : RecordKind.Page, Id: Guid.TryParse(Attr(node, "id"), out var id) ? id : Guid.Empty))
            .Where(link => link.Id != Guid.Empty);
        var targets = await pages.DescribeLinkTargetsAsync(links, cancellationToken);
        return targets.ToDictionary(
            target => (target.Kind, target.Id),
            target => target.State == LinkTargetState.Missing ? target.Kind == RecordKind.Area ? "Missing area" : "Missing page" : target.Title);
    }

    private async Task<Dictionary<Guid, TaskSnapshot>> TasksAsync(List<DocumentNode> nodes, CancellationToken cancellationToken)
    {
        var snapshots = new Dictionary<Guid, TaskSnapshot>();
        foreach (var id in IdsOf(nodes, "taskId", "taskRef"))
        {
            if (await tasks.FindAsync(id, cancellationToken) is { IsDeleted: false } task)
            {
                snapshots[id] = Snapshot(task);
            }
        }

        return snapshots;
    }

    private async Task<Dictionary<TaskListEmbed, TaskListSnapshot>> TaskListsAsync(List<DocumentNode> nodes, IReadOnlyList<Guid> pageAreaIds, CancellationToken cancellationToken)
    {
        var lists = new Dictionary<TaskListEmbed, TaskListSnapshot>();
        var areaNames = new Dictionary<Guid, string?>();
        foreach (var node in nodes.Where(node => node.Type == "taskQuery"))
        {
            var subAreas = node.Attrs?.GetValueOrDefault("subAreas") is { ValueKind: System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False } value ? value.GetBoolean() : (bool?)null;
            var settings = TaskListEmbed.From(Attr(node, "area"), subAreas, Attr(node, "status"), Attr(node, "due"), Attr(node, "priority"));
            if (lists.ContainsKey(settings))
            {
                continue;
            }

            foreach (var areaId in settings.AreasFor(pageAreaIds).Where(areaId => !areaNames.ContainsKey(areaId)))
            {
                areaNames[areaId] = (await areas.FindAsync(areaId, cancellationToken)) is { IsDeleted: false } area ? area.Name : null;
            }

            var shown = settings.NeedsPageArea(pageAreaIds)
                ? null
                : (await tasks.FindAsync(settings.ToFilter(pageAreaIds), cancellationToken)).Select(Snapshot).ToList();
            lists[settings] = new TaskListSnapshot(settings.Describe(pageAreaIds, id => areaNames.GetValueOrDefault(id)), shown);
        }

        return lists;
    }

    private TaskSnapshot Snapshot(WorkTask task)
    {
        string? due = null;
        if (task.DueAt is { } dueAt)
        {
            var local = TimeZoneRules.ToLocal(dueAt, clock.Zone);
            due = $"{MarkdownWriter.Day(DateOnly.FromDateTime(local.DateTime))}, {local.ToString("HH:mm", CultureInfo.InvariantCulture)}";
        }
        else if (task.DueDate is { } dueDate)
        {
            due = MarkdownWriter.Day(dueDate);
        }

        return new TaskSnapshot(task.Title, task.Status, due, task.Priority);
    }
}
