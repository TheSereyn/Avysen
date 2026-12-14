using System.Text;
using Avysen.Core.Areas;
using Avysen.Core.Attachments;
using Avysen.Core.Export;
using Avysen.Core.Pages;
using Avysen.Core.Tasks;
using Avysen.Core.Time;
using Avysen.Data.Areas;
using Avysen.Data.Attachments;
using Avysen.Data.Export;
using Avysen.Data.Pages;
using Avysen.Data.Tasks;

namespace Avysen.Data.Tests.Export;

/// <summary>Exporting a page to Markdown with its attachments, in real folders and a real database (#152).</summary>
public sealed class PageExportTests : IDisposable
{
    private readonly TemporaryDatabase _database = new();
    private readonly string _chosen = Path.Combine(Path.GetTempPath(), "avysen-tests", Guid.NewGuid().ToString("N"), "Chosen folder");

    public void Dispose()
    {
        _database.Dispose();
        var parent = Path.GetDirectoryName(_chosen)!;
        if (Directory.Exists(parent))
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    [Test]
    public async Task A_page_with_no_title_exports_as_Untitled()
    {
        var services = await ServicesAsync();
        var page = await services.Pages.CreateAsync("");

        var path = await services.Export.ExportAsync(page, _chosen);

        await Assert.That(path).IsEqualTo(Path.Combine(_chosen, "Untitled.md"));
        await Assert.That(await File.ReadAllTextAsync(path)).StartsWith("# Untitled");
    }

    [Test]
    public async Task A_page_exports_with_its_files_beside_it_and_its_embeds_as_snapshots()
    {
        var services = await ServicesAsync();
        var home = await services.Areas.CreateAsync("Home");
        var page = await services.Pages.CreateAsync("Garden: plan");
        await services.Pages.AddToAreaAsync(page, home.Id);
        page = (await services.Pages.FindAsync(page.Id))!;
        var picture = await AddFileAsync(services, "Seedlings.png", "picture bytes");
        var first = await AddFileAsync(services, "notes.txt", "first notes");
        var second = await AddFileAsync(services, "Notes.TXT", "second notes");
        // Due on different days, so the list's order is fixed.
        var task = await services.Tasks.CreateAsync("Water the beans", home.Id);
        await services.Tasks.RescheduleAsync(task, new DateOnly(2026, 12, 4));
        task = (await services.Tasks.FindAsync(task.Id))!;
        await services.Tasks.RescheduleAsync(await services.Tasks.CreateAsync("Sow leeks", home.Id), new DateOnly(2026, 12, 5));
        await SaveAsync(services, page, $$$"""
            {"type":"doc","content":[
              {"type":"paragraph","content":[{"type":"text","text":"Read "},{"type":"recordLink","attrs":{"kind":"area","id":"{{{home.Id}}}"}}]},
              {"type":"image","attrs":{"id":"{{{picture.Id}}}","alt":"Seedlings"}},
              {"type":"attachment","attrs":{"id":"{{{first.Id}}}","name":"notes.txt"}},
              {"type":"attachment","attrs":{"id":"{{{second.Id}}}","name":"Notes.TXT"}},
              {"type":"taskRef","attrs":{"taskId":"{{{task.Id}}}"}},
              {"type":"taskQuery","attrs":{"area":"this","subAreas":true,"status":"open","due":"any","priority":"any"}}
            ]}
            """);

        var path = await services.Export.ExportAsync(page, _chosen);

        await Assert.That(path).IsEqualTo(Path.Combine(_chosen, "Garden plan.md"));
        var files = Path.Combine(_chosen, "Garden plan files");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(files, "Seedlings.png"))).IsEqualTo("picture bytes");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(files, "notes.txt"))).IsEqualTo("first notes");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(files, "Notes (2).TXT"))).IsEqualTo("second notes");
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("""
            # Garden: plan

            Read Home

            ![Seedlings](<Garden plan files/Seedlings.png>)

            [notes.txt](<Garden plan files/notes.txt>)

            [Notes.TXT](<Garden plan files/Notes (2).TXT>)

            > **Task** (as of 3 December 2026)
            >
            > - [ ] Water the beans (To do, due 4 December 2026)

            > **Task list: Open tasks in Home and its sub-areas** (as of 3 December 2026)
            >
            > - [ ] Water the beans (To do, due 4 December 2026)
            > - [ ] Sow leeks (To do, due 5 December 2026)

            """.ReplaceLineEndings("\n"));
    }

    [Test]
    public async Task Exporting_again_never_replaces_what_is_there()
    {
        var services = await ServicesAsync();
        var page = await services.Pages.CreateAsync("Plan");
        var picture = await AddFileAsync(services, "a.png", "bytes");
        await SaveAsync(services, page, $$$"""{"type":"doc","content":[{"type":"image","attrs":{"id":"{{{picture.Id}}}","alt":"a"}}]}""");
        Directory.CreateDirectory(Path.Combine(_chosen, "Plan (2) files"));

        var first = await services.Export.ExportAsync(page, _chosen);
        await File.WriteAllTextAsync(first, "Edited after exporting");
        var second = await services.Export.ExportAsync(page, _chosen);

        await Assert.That(Path.GetFileName(first)).IsEqualTo("Plan.md");
        await Assert.That(await File.ReadAllTextAsync(first)).IsEqualTo("Edited after exporting");
        // "Plan (2)" is taken by a folder already there, so the next free name is used.
        await Assert.That(Path.GetFileName(second)).IsEqualTo("Plan (3).md");
        await Assert.That(await File.ReadAllTextAsync(second)).Contains("(<Plan (3) files/a.png>)");
        await Assert.That(Directory.GetFiles(Path.Combine(_chosen, "Plan (2) files"))).IsEmpty();
    }

    [Test]
    public async Task Without_a_chosen_folder_the_export_goes_to_the_data_directory()
    {
        var services = await ServicesAsync();
        var page = await services.Pages.CreateAsync("Notes");

        var path = await services.Export.ExportAsync(page, folder: null);

        await Assert.That(path).IsEqualTo(Path.Combine(_database.DataDirectory, ExportStore.FolderName, "Notes.md"));
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("# Notes\n");
        await Assert.That(Directory.Exists(Path.Combine(_database.DataDirectory, ExportStore.FolderName, "Notes files"))).IsFalse();
    }

    [Test]
    public async Task A_file_that_is_missing_or_in_the_trash_is_said_to_be_so()
    {
        var services = await ServicesAsync();
        var page = await services.Pages.CreateAsync("Gaps");
        var lost = await AddFileAsync(services, "lost.pdf", "gone soon");
        File.Delete(Path.Combine(AttachmentFolder.InDirectory(_database.DataDirectory).Path, lost.Hash));
        var task = await services.Tasks.CreateAsync("Binned");
        await services.Tasks.DeleteAsync(task);
        await SaveAsync(services, page, $$$"""
            {"type":"doc","content":[{"type":"attachment","attrs":{"id":"{{{lost.Id}}}","name":"lost.pdf"}},{"type":"taskRef","attrs":{"taskId":"{{{task.Id}}}"}}]}
            """);

        var markdown = await File.ReadAllTextAsync(await services.Export.ExportAsync(page, _chosen));

        await Assert.That(markdown).Contains("(File not exported: lost.pdf)");
        await Assert.That(markdown).Contains("> This task is in the trash or no longer exists.");
        await Assert.That(Directory.Exists(Path.Combine(_chosen, "Gaps files"))).IsFalse();
    }

    private sealed record Services(PageService Pages, AreaService Areas, TaskService Tasks, AttachmentService Attachments, PageExportService Export);

    private async Task<Services> ServicesAsync()
    {
        await _database.CreateMigrator().MigrateAsync();
        var areaStore = new AreaStore(_database);
        var pages = new PageService(new PageStore(_database), areaStore, _database.Time);
        var areas = new AreaService(areaStore, _database.Time);
        var clock = new UserClock(_database.Time);
        var tasks = new TaskService(new TaskStore(_database), areaStore, clock);
        var attachments = new AttachmentService(new AttachmentStore(_database, AttachmentFolder.InDirectory(_database.DataDirectory), _database.Time));
        return new Services(pages, areas, tasks, attachments,
            new PageExportService(pages, tasks, areas, attachments, new ExportStore(_database.DataDirectory), clock));
    }

    private static Task<Attachment> AddFileAsync(Services services, string name, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return services.Attachments.AddAsync(new MemoryStream(bytes), name, "application/octet-stream", bytes.Length);
    }

    private static async Task SaveAsync(Services services, LibraryPage page, string json) =>
        await services.Pages.SaveContentAsync(await services.Pages.GetContentAsync(page), Encoding.UTF8.GetBytes(json));
}
