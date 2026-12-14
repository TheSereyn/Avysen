using Avysen.Core.Tasks;
using Avysen.UI.Pages;
using Avysen.UI.Tasks;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Assertions.Enums;

namespace Avysen.UI.Tests.Pages;

/// <summary>The task embeds and "Create task here" (#150).</summary>
public class TaskEmbedScreenTests
{
    [Test]
    public async Task A_task_embed_shows_the_task_as_a_row_that_opens_it_and_follows_changes()
    {
        using var context = new AppTestContext();
        var task = await context.Tasks.CreateAsync("Order the seeds");
        var embed = context.Render<EmbeddedTask>(parameters => parameters.Add(p => p.TaskId, task.Id));

        await Assert.That(embed.Find("a.title").GetAttribute("href")).IsEqualTo($"tasks/{task.Id}");

        embed.Find("input.ring").Click();

        embed.WaitForAssertion(() => embed.Find("input.ring").HasAttribute("checked"));
        await Assert.That((await context.Tasks.FindAsync(task.Id))!.Status).IsEqualTo(WorkTaskStatus.Done);
    }

    [Test]
    public async Task A_task_embed_shows_the_newest_read_when_an_older_one_finishes_last()
    {
        using var context = new AppTestContext();
        var task = await context.Tasks.CreateAsync("Order the seeds");
        var embed = context.Render<EmbeddedTask>(parameters => parameters.Add(p => p.TaskId, task.Id));
        var slow = new TaskCompletionSource();
        context.TaskStore.HoldReads = slow;
        // The editor renders the embed again, and its read is slow; the task is completed meanwhile.
        var rendering = embed.InvokeAsync(() => embed.Instance.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?> { ["TaskId"] = task.Id })));
        context.TaskStore.HoldReads = null;
        await context.Tasks.CompleteAsync((await context.Tasks.FindAsync(task.Id))!);
        await embed.InvokeAsync(() => context.Services.GetRequiredService<TaskChanges>().NotifyAsync());
        embed.WaitForState(() => embed.Find("input.ring").HasAttribute("checked"));

        slow.SetResult();
        await rendering;

        await Assert.That(embed.Find("input.ring").HasAttribute("checked")).IsTrue();
    }

    [Test]
    public async Task A_task_list_embed_shows_the_newest_read_when_an_older_one_finishes_last()
    {
        using var context = new AppTestContext();
        await context.Tasks.CreateAsync("Order the seeds");
        var embed = context.Render<EmbeddedTaskList>(parameters => parameters.Add(p => p.Area, "any").Add(p => p.EmbedKey, "embed-1"));
        var slow = new TaskCompletionSource();
        context.TaskStore.HoldReads = slow;
        var rendering = embed.InvokeAsync(() => embed.Instance.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?> { ["Area"] = "any", ["EmbedKey"] = "embed-1" })));
        context.TaskStore.HoldReads = null;
        await context.Tasks.CreateAsync("Water the plants");
        await embed.InvokeAsync(() => context.Services.GetRequiredService<TaskChanges>().NotifyAsync());
        embed.WaitForState(() => embed.FindAll(".task .title").Count == 2);

        slow.SetResult();
        await rendering;

        await Assert.That(embed.FindAll(".task .title").Select(title => title.TextContent)).IsEquivalentTo(["Order the seeds", "Water the plants"]);
    }

    [Test]
    public async Task A_task_embed_says_when_its_task_is_gone_or_in_the_trash()
    {
        using var context = new AppTestContext();
        var task = await context.Tasks.CreateAsync("Order the seeds");
        await context.Tasks.DeleteAsync(task);

        var trashed = context.Render<EmbeddedTask>(parameters => parameters.Add(p => p.TaskId, task.Id));
        var missing = context.Render<EmbeddedTask>(parameters => parameters.Add(p => p.TaskId, Guid.CreateVersion7()));

        await Assert.That(trashed.Find(".gone").TextContent).IsEqualTo("This task is in the trash or no longer exists.");
        await Assert.That(missing.Find(".gone").TextContent).IsEqualTo("This task is in the trash or no longer exists.");
    }

    [Test]
    public async Task A_task_list_embed_lists_the_page_s_area_says_what_it_shows_and_writes_new_settings_through_the_editor()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Tasks.CreateAsync("Fix the gate", home.Id);
        await context.Tasks.CreateAsync("Elsewhere");
        var updates = context.Editor.Mounts.Setup<bool>("updateEmbed", _ => true);
        updates.SetResult(true);

        var embed = context.Render<EmbeddedTaskList>(parameters => parameters
            .Add(p => p.PageAreaIds, [home.Id.ToString()])
            .Add(p => p.EmbedKey, "embed-1"));

        await Assert.That(embed.Find(".summary").TextContent).IsEqualTo("Open tasks in Home and its sub-areas");
        await Assert.That(embed.FindAll(".task .title").Select(title => title.TextContent)).IsEquivalentTo(["Fix the gate"]);

        embed.Find("button[aria-expanded]").Click();
        await Assert.That(embed.Find("#embed-1-sub-areas").GetAttribute("value")).IsEqualTo("true");
        embed.Find("#embed-1-due").Change("today");

        var update = context.Editor.Mounts.Invocations["updateEmbed"].Single();
        await Assert.That(update.Arguments[0]).IsEqualTo("embed-1");
        var attrs = update.Arguments[1]!;
        await Assert.That(attrs.GetType().GetProperty("due")!.GetValue(attrs)).IsEqualTo("today");
        await Assert.That(attrs.GetType().GetProperty("area")!.GetValue(attrs)).IsEqualTo("this");
    }

    [Test]
    public async Task A_task_list_for_this_area_on_a_page_without_one_says_so()
    {
        using var context = new AppTestContext();
        await context.Tasks.CreateAsync("Anything");

        var embed = context.Render<EmbeddedTaskList>(parameters => parameters.Add(p => p.EmbedKey, "embed-1"));

        await Assert.That(embed.Find(".note").TextContent).Contains("Add the page to an Area from the Area's Add pages");
        await Assert.That(embed.FindAll(".task")).IsEmpty();
    }

    [Test]
    public async Task Settings_from_the_document_choose_what_the_list_shows()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var done = await context.Tasks.CreateAsync("Paint the shed", home.Id);
        await context.Tasks.CompleteAsync(done);
        await context.Tasks.CreateAsync("Fix the gate", home.Id);
        await context.Tasks.CreateAsync("Somewhere else");

        var embed = context.Render<EmbeddedTaskList>(parameters => parameters
            .Add(p => p.Area, "any")
            .Add(p => p.Status, "done")
            .Add(p => p.EmbedKey, "embed-1"));

        await Assert.That(embed.Find(".summary").TextContent).IsEqualTo("Done tasks in any area");
        await Assert.That(embed.FindAll(".task .title").Select(title => title.TextContent)).IsEquivalentTo(["Paint the shed"]);
    }

    [Test]
    public async Task The_new_task_dialog_given_an_area_makes_the_task_there_and_hands_it_back_instead_of_opening_it()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        WorkTask? created = null;
        var dialog = context.Render<NewTaskDialog>(parameters => parameters
            .Add(p => p.Areas, [home])
            .Add(p => p.OnCreated, (WorkTask task) => created = task)
            .Add(p => p.OnClose, () => { }));
        var start = context.CurrentUri;

        dialog.Find("#new-task-name").Change("Book the service");
        dialog.Find("form").Submit();

        await Assert.That(created?.Title).IsEqualTo("Book the service");
        await Assert.That(created?.AreaId).IsEqualTo(home.Id);
        await Assert.That(context.CurrentUri).IsEqualTo(start);
    }

    [Test]
    public async Task Create_task_here_asks_for_a_title_and_gives_the_editor_a_task_in_the_page_s_area()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var page = await context.Pages.CreateAsync("Boiler");
        await context.Pages.AddToAreaAsync(page, home.Id);
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var editor = screen.FindComponent<DocumentEditor>();

        var asked = editor.InvokeAsync(editor.Instance.CreateTaskHere);
        screen.Find("#new-task-name").Change("Book the service");
        screen.Find("#new-task-name").Closest("form")!.Submit();
        var taskId = await asked;

        var task = (await context.Tasks.FindAsync(Guid.Parse(taskId!)))!;
        await Assert.That((task.Title, task.AreaId)).IsEqualTo(("Book the service", (Guid?)home.Id));
        await Assert.That(screen.FindAll("#new-task-name")).IsEmpty();
    }

    [Test]
    public async Task Cancelling_create_task_here_makes_nothing()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Boiler");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var editor = screen.FindComponent<DocumentEditor>();

        var asked = editor.InvokeAsync(editor.Instance.CreateTaskHere);
        screen.FindAll("button").Single(button => button.TextContent == "Cancel").Click();

        await Assert.That(await asked).IsNull();
        await Assert.That(await context.Tasks.FindAsync(new TaskFilter())).IsEmpty();
    }

    [Test]
    public async Task The_same_page_gives_its_embeds_the_area_it_is_opened_from_or_all_its_areas_from_pages()
    {
        using var context = new AppTestContext();
        var (home, work, page) = await PageInTwoAreasAsync(context);

        var fromHome = context.Render<PageView>(parameters => parameters.Add(p => p.AreaId, home.Id).Add(p => p.Id, page.Id));
        var fromWork = context.Render<PageView>(parameters => parameters.Add(p => p.AreaId, work.Id).Add(p => p.Id, page.Id));
        var fromPages = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        await Assert.That(fromHome.FindComponent<DocumentEditor>().Instance.PageAreaIds).IsEquivalentTo([home.Id]);
        await Assert.That(fromWork.FindComponent<DocumentEditor>().Instance.PageAreaIds).IsEquivalentTo([work.Id]);
        await Assert.That(fromPages.FindComponent<DocumentEditor>().Instance.PageAreaIds).IsEquivalentTo([home.Id, work.Id], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Embeds_follow_a_page_opened_from_one_area_to_another()
    {
        using var context = new AppTestContext();
        var (home, work, page) = await PageInTwoAreasAsync(context);
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.AreaId, home.Id).Add(p => p.Id, page.Id));

        screen.Render(parameters => parameters.Add(p => p.AreaId, work.Id).Add(p => p.Id, page.Id));

        await Assert.That(screen.FindComponent<DocumentEditor>().Instance.PageAreaIds).IsEquivalentTo([work.Id]);
        var change = context.Editor.Mounts.Invocations["setEmbedContext"].Single();
        await Assert.That(change.Arguments[0]).IsNotNull();
    }

    [Test]
    public async Task A_task_list_embed_set_to_this_area_lists_each_area_s_tasks_and_says_which()
    {
        using var context = new AppTestContext();
        var (home, work, _) = await PageInTwoAreasAsync(context);
        await context.Tasks.CreateAsync("Fix the gate", home.Id);
        await context.Tasks.CreateAsync("File the report", work.Id);
        await context.Tasks.CreateAsync("Elsewhere");

        var inHome = context.Render<EmbeddedTaskList>(parameters => parameters.Add(p => p.PageAreaIds, [home.Id.ToString()]).Add(p => p.EmbedKey, "a"));
        var inBoth = context.Render<EmbeddedTaskList>(parameters => parameters.Add(p => p.PageAreaIds, [home.Id.ToString(), work.Id.ToString()]).Add(p => p.EmbedKey, "b"));

        await Assert.That(inHome.Find(".summary").TextContent).IsEqualTo("Open tasks in Home and its sub-areas");
        await Assert.That(inHome.FindAll(".task .title").Select(title => title.TextContent)).IsEquivalentTo(["Fix the gate"]);
        await Assert.That(inBoth.Find(".summary").TextContent).IsEqualTo("Open tasks in Home and Work and their sub-areas");
        await Assert.That(inBoth.FindAll(".task .title").Select(title => title.TextContent)).IsEquivalentTo(["Fix the gate", "File the report"]);
    }

    [Test]
    public async Task A_task_list_embed_set_to_a_named_area_ignores_the_page_s_areas()
    {
        using var context = new AppTestContext();
        var (home, work, _) = await PageInTwoAreasAsync(context);
        await context.Tasks.CreateAsync("Fix the gate", home.Id);
        await context.Tasks.CreateAsync("File the report", work.Id);

        var embed = context.Render<EmbeddedTaskList>(parameters => parameters
            .Add(p => p.Area, work.Id.ToString("D")).Add(p => p.PageAreaIds, [home.Id.ToString()]).Add(p => p.EmbedKey, "a"));

        await Assert.That(embed.Find(".summary").TextContent).IsEqualTo("Open tasks in Work and its sub-areas");
        await Assert.That(embed.FindAll(".task .title").Select(title => title.TextContent)).IsEquivalentTo(["File the report"]);
    }

    [Test]
    public async Task A_task_list_embed_on_a_page_in_no_area_says_so()
    {
        using var context = new AppTestContext();

        var embed = context.Render<EmbeddedTaskList>(parameters => parameters.Add(p => p.PageAreaIds, []).Add(p => p.EmbedKey, "a"));

        await Assert.That(embed.Find(".note").TextContent).Contains("Add the page to an Area from the Area's Add pages");
    }

    [Test]
    public async Task Create_task_here_makes_the_task_in_the_area_the_page_is_opened_from()
    {
        using var context = new AppTestContext();
        var (_, work, page) = await PageInTwoAreasAsync(context);
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.AreaId, work.Id).Add(p => p.Id, page.Id));
        var editor = screen.FindComponent<DocumentEditor>();

        var asked = editor.InvokeAsync(editor.Instance.CreateTaskHere);
        await Assert.That(screen.FindAll("#new-task-area")).IsEmpty();
        screen.Find("#new-task-name").Change("Book the service");
        screen.Find("#new-task-name").Closest("form")!.Submit();

        var task = (await context.Tasks.FindAsync(Guid.Parse((await asked)!)))!;
        await Assert.That(task.AreaId).IsEqualTo(work.Id);
    }

    [Test]
    public async Task Create_task_here_from_pages_offers_the_page_s_areas_with_the_first_chosen()
    {
        using var context = new AppTestContext();
        var (home, work, page) = await PageInTwoAreasAsync(context);
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var editor = screen.FindComponent<DocumentEditor>();

        var first = editor.InvokeAsync(editor.Instance.CreateTaskHere);
        await Assert.That(screen.FindAll("#new-task-area option").Select(option => option.TextContent)).IsEquivalentTo(["Home", "Work"], CollectionOrdering.Matching);
        await Assert.That(screen.Find("#new-task-area").GetAttribute("value")).IsEqualTo(home.Id.ToString("D"));
        screen.Find("#new-task-name").Change("Book the service");
        screen.Find("#new-task-name").Closest("form")!.Submit();
        var inHome = (await context.Tasks.FindAsync(Guid.Parse((await first)!)))!;

        var second = editor.InvokeAsync(editor.Instance.CreateTaskHere);
        screen.Find("#new-task-area").Change(work.Id.ToString("D"));
        screen.Find("#new-task-name").Change("Send the invoice");
        screen.Find("#new-task-name").Closest("form")!.Submit();
        var inWork = (await context.Tasks.FindAsync(Guid.Parse((await second)!)))!;

        await Assert.That(inHome.AreaId).IsEqualTo(home.Id);
        await Assert.That(inWork.AreaId).IsEqualTo(work.Id);
    }

    private static async Task<(Core.Areas.Area Home, Core.Areas.Area Work, Core.Pages.LibraryPage Page)> PageInTwoAreasAsync(AppTestContext context)
    {
        var home = await context.Areas.CreateAsync("Home");
        var work = await context.Areas.CreateAsync("Work");
        var page = await context.Pages.CreateAsync("Boiler");
        await context.Pages.AddToAreaAsync(page, home.Id);
        await context.Pages.AddToAreaAsync(page, work.Id);
        return (home, work, page);
    }
}
