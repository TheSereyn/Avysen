using System.Text;
using System.Text.RegularExpressions;
using Avysen.Core.Areas;
using Avysen.Core.Pages;
using Avysen.Core.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>Live task embeds in pages (#150), in a real browser.</summary>
public class TaskEmbedTests
{
    [Test]
    public async Task Ticking_a_task_updates_both_its_embeds_offers_undo_and_text_undo_never_reopens_it()
    {
        await using var host = await BrowserHost.StartAsync();
        var (pages, tasks) = Services(host);
        var task = await tasks.CreateAsync("Order the seeds");
        var page = await pages.CreateAsync("Garden");
        await SaveAsync(pages, page, TaskRef(task.Id), Paragraph("Between"), TaskRef(task.Id));
        await OpenAsync(host, page);
        var rings = host.Page.GetByRole(AriaRole.Checkbox, new() { Name = "Done: Order the seeds" });
        await Assertions.Expect(rings).ToHaveCountAsync(2);

        // The ring shows the task as saved, so it is clicked rather than checked.
        await rings.First.ClickAsync();

        await Assertions.Expect(rings.Nth(0)).ToBeCheckedAsync();
        await Assertions.Expect(rings.Nth(1)).ToBeCheckedAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Status).Filter(new() { HasText = "Completed: “Order the seeds”" })).ToBeVisibleAsync();
        await Assert.That((await tasks.FindAsync(task.Id))!.Status).IsEqualTo(WorkTaskStatus.Done);

        // Undoing text in the editor undoes typing, never the task.
        await Editor(host).GetByText("Between").ClickAsync();
        await host.Page.Keyboard.TypeAsync(" more");
        await host.Page.Keyboard.PressAsync("Control+z");
        await host.Page.Keyboard.PressAsync("Control+z");
        await Assertions.Expect(rings.Nth(1)).ToBeCheckedAsync();
        await Assert.That((await tasks.FindAsync(task.Id))!.Status).IsEqualTo(WorkTaskStatus.Done);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task A_task_embed_opens_its_task()
    {
        await using var host = await BrowserHost.StartAsync();
        var (pages, tasks) = Services(host);
        var task = await tasks.CreateAsync("Order the seeds");
        var page = await pages.CreateAsync("Garden");
        await SaveAsync(pages, page, TaskRef(task.Id));
        await OpenAsync(host, page);

        await Editor(host).GetByRole(AriaRole.Link, new() { Name = "Order the seeds" }).ClickAsync();

        await Assertions.Expect(host.Page).ToHaveURLAsync(new Regex($"/tasks/{task.Id}$"));
    }

    [Test]
    public async Task Create_task_here_makes_a_task_in_the_page_s_area_and_embeds_it_and_removing_the_embed_keeps_the_task()
    {
        await using var host = await BrowserHost.StartAsync();
        var (pages, tasks) = Services(host);
        var home = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        var page = await pages.CreateAsync("Boiler");
        await pages.AddToAreaAsync(page, home.Id);
        await OpenAsync(host, page);
        var keyboard = host.Page.Keyboard;

        await Editor(host).ClickAsync();
        await keyboard.TypeAsync("/create");
        await keyboard.PressAsync("Enter");
        var dialog = host.Page.GetByRole(AriaRole.Dialog, new() { Name = "New task" });
        await Assertions.Expect(dialog.GetByLabel("Title")).ToBeFocusedAsync();
        await keyboard.TypeAsync("Book the service");
        await keyboard.PressAsync("Enter");

        await Assertions.Expect(dialog).ToBeHiddenAsync();
        await Assertions.Expect(Editor(host).GetByRole(AriaRole.Link, new() { Name = "Book the service" })).ToBeVisibleAsync();
        var made = (await tasks.FindAsync(new TaskFilter())).Single();
        await Assert.That((made.Title, made.AreaId)).IsEqualTo(("Book the service", (Guid?)home.Id));
        await Editor(host).BlurAsync();
        await WaitForAsync(async () => (await pages.GetContentAsync(page)).Json.Contains(made.Id.ToString(), StringComparison.Ordinal));
        await Assert.That((await pages.GetLinksFromAsync(page)).Select(link => (link.TargetKind, link.TargetId, link.Kind)))
            .IsEquivalentTo([(RecordKind.Task, made.Id, LinkKind.Embed)]);

        // Selecting the embed and deleting it takes it out of the page, and leaves the task.
        await Editor(host).Locator(".embed").ClickAsync(new() { Position = new() { X = 4, Y = 4 } });
        await keyboard.PressAsync("Delete");
        await Assertions.Expect(Editor(host).Locator(".embed")).ToHaveCountAsync(0);
        await Editor(host).BlurAsync();
        await WaitForAsync(async () => !(await pages.GetContentAsync(page)).Json.Contains(made.Id.ToString(), StringComparison.Ordinal));
        await Assert.That((await pages.GetContentAsync(page)).Json).DoesNotContain(made.Id.ToString());
        var kept = (await tasks.FindAsync(made.Id))!;
        await Assert.That((kept.DeletedAt, kept.IsArchived, kept.Status)).IsEqualTo(((DateTimeOffset?)null, false, WorkTaskStatus.ToDo));
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task A_task_list_shows_the_page_s_area_and_its_settings_change_by_keyboard_and_save_with_the_page()
    {
        await using var host = await BrowserHost.StartAsync();
        var (pages, tasks) = Services(host);
        var areas = host.Services.GetRequiredService<AreaService>();
        var home = await areas.CreateAsync("Home");
        var garden = await areas.CreateAsync("Garden", home.Id);
        await tasks.CreateAsync("Fix the gate", home.Id);
        await tasks.CreateAsync("Mow the lawn", garden.Id);
        var done = await tasks.CreateAsync("Paint the shed", garden.Id);
        await tasks.CompleteAsync(done);
        await tasks.CreateAsync("Elsewhere");
        var page = await pages.CreateAsync("House jobs");
        await pages.AddToAreaAsync(page, home.Id);
        await OpenAsync(host, page);
        var keyboard = host.Page.Keyboard;

        await Editor(host).ClickAsync();
        await keyboard.TypeAsync("/tasks");
        await keyboard.PressAsync("Enter");

        var embed = Editor(host).Locator(".embedded-task-list");
        await Assertions.Expect(embed.Locator(".summary")).ToHaveTextAsync("Open tasks in Home and its sub-areas");
        await Assertions.Expect(embed.Locator(".task .title")).ToHaveTextAsync(["Fix the gate", "Mow the lawn"]);

        // By keyboard: down to the text below, back up onto the embed, into it, open Settings, and choose Done.
        await keyboard.PressAsync("ArrowDown");
        await Assertions.Expect(Editor(host).Locator(".embed.selected")).ToHaveCountAsync(0);
        await keyboard.PressAsync("ArrowUp");
        await Assertions.Expect(Editor(host).Locator(".embed.selected")).ToBeVisibleAsync();
        await keyboard.PressAsync("Enter");
        await Assertions.Expect(embed.GetByRole(AriaRole.Button, new() { Name = "Settings" })).ToBeFocusedAsync();
        await keyboard.PressAsync("Enter");
        var status = embed.GetByLabel("Status");
        await status.FocusAsync();
        await Assertions.Expect(status).ToBeFocusedAsync();
        await keyboard.PressAsync("ArrowDown");
        await keyboard.PressAsync("ArrowDown");

        await Assertions.Expect(embed.Locator(".summary")).ToHaveTextAsync("Done tasks in Home and its sub-areas");
        await Assertions.Expect(embed.Locator(".task .title")).ToHaveTextAsync(["Paint the shed"]);
        await keyboard.PressAsync("Escape");
        await Editor(host).BlurAsync();
        await WaitForAsync(async () => (await pages.GetContentAsync(page)).Json.Contains("\"status\":\"done\"", StringComparison.Ordinal));
        await Assert.That((await pages.GetContentAsync(page)).Json).Contains("\"type\":\"taskQuery\"");
        await Assert.That((await pages.GetContentAsync(page)).Json).DoesNotContain("Paint the shed");
        await Assert.That(OtherThanVirtualListSpacers(await host.Violations.ListAsync())).IsEmpty();
    }

    [Test]
    public async Task A_task_list_for_this_area_follows_the_page_into_an_area()
    {
        await using var host = await BrowserHost.StartAsync();
        var (pages, tasks) = Services(host);
        var areas = host.Services.GetRequiredService<AreaService>();
        var home = await areas.CreateAsync("Home");
        var work = await areas.CreateAsync("Work");
        await tasks.CreateAsync("Fix the gate", home.Id);
        await tasks.CreateAsync("Send the report", work.Id);
        var page = await pages.CreateAsync("Jobs");
        await SaveAsync(pages, page, """{"type":"taskQuery","attrs":{"area":"this","subAreas":true,"status":"open","due":"any","priority":"any"}}""");
        await OpenAsync(host, page);
        var embed = Editor(host).Locator(".embedded-task-list");
        await Assertions.Expect(embed.Locator(".note")).ToContainTextAsync("Add the page to an Area from the Area's Add pages");

        // The page is added to its Area from the Area's own screens; here it's done in the data and the page opened again.
        await pages.AddToAreaAsync(page, work.Id);
        await OpenAsync(host, page);
        await Assertions.Expect(host.Page.Locator(".page-header .summary").GetByRole(AriaRole.Link, new() { Name = "Work" })).ToBeVisibleAsync();

        await Assertions.Expect(embed.Locator(".task .title")).ToHaveTextAsync(["Send the report"]);
    }

    [Test]
    public async Task The_same_page_lists_each_area_s_own_tasks_from_that_area_and_all_of_them_from_pages_and_reloading_keeps_it()
    {
        await using var host = await BrowserHost.StartAsync();
        var (pages, tasks) = Services(host);
        var areas = host.Services.GetRequiredService<AreaService>();
        var home = await areas.CreateAsync("Home");
        var work = await areas.CreateAsync("Work");
        await tasks.CreateAsync("Fix the gate", home.Id);
        await tasks.CreateAsync("Send the report", work.Id);
        await tasks.CreateAsync("Elsewhere");
        var page = await pages.CreateAsync("Jobs");
        await pages.AddToAreaAsync(page, home.Id);
        await pages.AddToAreaAsync(page, work.Id);
        await SaveAsync(pages, page, """{"type":"taskQuery","attrs":{"area":"this","subAreas":true,"status":"open","due":"any","priority":"any"}}""");
        var embed = Editor(host).Locator(".embedded-task-list");

        await host.OpenAsync($"/areas/{home.Id}/pages/{page.Id}");
        await Assertions.Expect(embed.Locator(".summary")).ToHaveTextAsync("Open tasks in Home and its sub-areas");
        await Assertions.Expect(embed.Locator(".task .title")).ToHaveTextAsync(["Fix the gate"]);

        await host.Page.ReloadAsync();
        await Assertions.Expect(embed.Locator(".summary")).ToHaveTextAsync("Open tasks in Home and its sub-areas");
        await Assertions.Expect(embed.Locator(".task .title")).ToHaveTextAsync(["Fix the gate"]);

        await host.OpenAsync($"/areas/{work.Id}/pages/{page.Id}");
        await Assertions.Expect(embed.Locator(".summary")).ToHaveTextAsync("Open tasks in Work and its sub-areas");
        await Assertions.Expect(embed.Locator(".task .title")).ToHaveTextAsync(["Send the report"]);

        await host.OpenAsync($"/pages/{page.Id}");
        await Assertions.Expect(embed.Locator(".summary")).ToHaveTextAsync("Open tasks in Home and Work and their sub-areas");
        await Assertions.Expect(embed.Locator(".task .title")).ToHaveTextAsync(["Fix the gate", "Send the report"]);
        await Assert.That(OtherThanVirtualListSpacers(await host.Violations.ListAsync())).IsEmpty();
    }

    [Test]
    public async Task Create_task_here_uses_the_area_the_page_is_opened_from_and_offers_the_page_s_areas_from_pages()
    {
        await using var host = await BrowserHost.StartAsync();
        var (pages, tasks) = Services(host);
        var areas = host.Services.GetRequiredService<AreaService>();
        var home = await areas.CreateAsync("Home");
        var work = await areas.CreateAsync("Work");
        var page = await pages.CreateAsync("Jobs");
        await pages.AddToAreaAsync(page, home.Id);
        await pages.AddToAreaAsync(page, work.Id);
        var keyboard = host.Page.Keyboard;
        var dialog = host.Page.GetByRole(AriaRole.Dialog, new() { Name = "New task" });

        await host.OpenAsync($"/areas/{work.Id}/pages/{page.Id}");
        await host.Page.Locator(".ProseMirror").WaitForAsync();
        await Editor(host).ClickAsync();
        await keyboard.TypeAsync("/create");
        await keyboard.PressAsync("Enter");
        await Assertions.Expect(dialog.GetByLabel("Title")).ToBeFocusedAsync();
        await Assertions.Expect(dialog.GetByLabel("Area")).ToHaveCountAsync(0);
        await keyboard.TypeAsync("Send the invoice");
        await keyboard.PressAsync("Enter");
        await Assertions.Expect(dialog).ToBeHiddenAsync();

        await OpenAsync(host, page);
        await Editor(host).ClickAsync();
        await keyboard.TypeAsync("/create");
        await keyboard.PressAsync("Enter");
        await Assertions.Expect(dialog.GetByLabel("Title")).ToBeFocusedAsync();
        await Assertions.Expect(dialog.GetByLabel("Area")).ToHaveValueAsync(home.Id.ToString("D"));
        await keyboard.TypeAsync("Book the service");
        await keyboard.PressAsync("Enter");
        await Assertions.Expect(dialog).ToBeHiddenAsync();

        var made = await tasks.FindAsync(new TaskFilter());
        await Assert.That(made.Select(task => (task.Title, task.AreaId))).IsEquivalentTo([("Send the invoice", (Guid?)work.Id), ("Book the service", (Guid?)home.Id)]);
    }

    /// <summary>
    /// Every task list, here as in the task views, is a VirtualList. Blazor gives its spacers a style attribute, which the
    /// policy blocks and reports; VirtualList then sets the same height by script. Anything else is a real violation.
    /// </summary>
    private static IEnumerable<string> OtherThanVirtualListSpacers(IEnumerable<string> violations) =>
        violations.Where(violation => !(violation.StartsWith("style-src-attr inline ", StringComparison.Ordinal) && violation.Contains("/_framework/blazor.web.", StringComparison.Ordinal)));

    private static (PageService Pages, TaskService Tasks) Services(BrowserHost host) =>
        (host.Services.GetRequiredService<PageService>(), host.Services.GetRequiredService<TaskService>());

    private static string TaskRef(Guid id) => $$$"""{"type":"taskRef","attrs":{"taskId":"{{{id}}}"}}""";

    private static string Paragraph(string text) => $$$"""{"type":"paragraph","content":[{"type":"text","text":"{{{text}}}"}]}""";

    private static async Task SaveAsync(PageService pages, LibraryPage page, params string[] blocks) =>
        await pages.SaveContentAsync(await pages.GetContentAsync(page), Encoding.UTF8.GetBytes(
            $$$"""{"type":"doc","content":[{{{string.Join(",", blocks)}}},{"type":"paragraph"}]}"""));

    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!await condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }
    }

    private static async Task OpenAsync(BrowserHost host, LibraryPage page)
    {
        await host.OpenAsync($"/pages/{page.Id}");
        await host.Page.Locator(".ProseMirror").WaitForAsync();
    }

    private static ILocator Editor(BrowserHost host) => host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" });
}
