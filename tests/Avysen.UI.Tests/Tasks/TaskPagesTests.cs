using Avysen.Core.Tasks;
using Avysen.UI.Layout;
using Avysen.UI.Pages;
using Avysen.UI.Tasks;
using Avysen.UI.Toasts;
using Bunit;
using Microsoft.AspNetCore.Components.Web;

namespace Avysen.UI.Tests.Tasks;

public class TaskPagesTests
{
    private static readonly KeyboardEventArgs _ctrlN = new() { Key = "n", Code = "KeyN", CtrlKey = true };

    [Test]
    public async Task Ctrl_n_opens_a_new_task_dialog_that_creates_the_task_and_opens_it()
    {
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>();

        layout.Find(".app").KeyDown(_ctrlN);
        var dialog = layout.Find("[role=dialog]");
        await Assert.That(layout.Find("#" + dialog.GetAttribute("aria-labelledby")).TextContent).IsEqualTo("New task");
        context.JSInterop.VerifyFocusAsyncInvoke();

        layout.Find("#new-task-name").Change("Water the plants");
        layout.Find("[role=dialog] form").Submit();

        var task = (await context.Tasks.ListAsync()).Single();
        await Assert.That(task.Title).IsEqualTo("Water the plants");
        await Assert.That(context.CurrentUri).EndsWith($"/tasks/{task.Id}");
        await Assert.That(layout.FindAll("[role=dialog]")).IsEmpty();
    }

    [Test]
    public async Task Escape_closes_the_new_task_dialog_without_creating_a_task()
    {
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>();
        layout.Find(".app").KeyDown(_ctrlN);

        layout.Find("#new-task-name").KeyDown(new KeyboardEventArgs { Key = "Escape", Code = "Escape" });

        await Assert.That(layout.FindAll("[role=dialog]")).IsEmpty();
        await Assert.That(await context.Tasks.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task The_new_task_dialog_says_when_the_title_is_missing()
    {
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>();
        layout.Find(".app").KeyDown(_ctrlN);

        layout.Find("[role=dialog] form").Submit();

        await Assert.That(layout.Find("[role=dialog] [role=alert]").TextContent).IsEqualTo("A task needs a title.");
    }

    [Test]
    public async Task The_keyboard_shortcuts_list_ctrl_n()
    {
        await Assert.That(KeyboardShortcuts.All.Select(shortcut => shortcut.Action)).Contains("New task");
    }

    [Test]
    public async Task All_tasks_adds_a_task_and_lists_it_with_its_status_due_date_and_area()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Tasks.CreateAsync(new TaskDetails("Mow the lawn", "", WorkTaskStatus.Waiting, Priority.High, new DateOnly(2026, 7, 3), new TimeOnly(13, 0), home.Id));
        var page = context.Render<AllTasksPage>();

        page.Find("input").Change("Buy milk");
        page.Find("form").Submit();

        var rows = page.FindAll(".task-row");
        await Assert.That(rows.Count).IsEqualTo(2);
        var mow = rows.Single(row => row.TextContent.Contains("Mow the lawn"));
        await Assert.That(mow.TextContent).Contains("Waiting");
        await Assert.That(mow.TextContent).Contains("High priority");
        await Assert.That(mow.TextContent).Contains("Friday");
        await Assert.That(mow.TextContent).Contains("Home");
        await Assert.That(rows.Count(row => row.TextContent.Contains("Buy milk"))).IsEqualTo(1);
    }

    [Test]
    public async Task The_task_page_saves_changes_and_shows_them_in_the_activity()
    {
        using var context = new AppTestContext();
        var task = await context.Tasks.CreateAsync("Mow the lawn");
        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, task.Id));

        page.Find("#task-status").Change(WorkTaskStatus.Done.ToString());
        page.Find("#task-due-date").Change("2026-07-04");
        page.Find("#task-form").Submit();

        await Assert.That(page.Find(".buttons [role=status]").TextContent).IsEqualTo("Saved");
        var activity = page.FindAll(".activity .content").Select(entry => entry.TextContent.Trim()).ToList();
        await Assert.That(activity).IsEquivalentTo(["Created", "Status: To do → Done", "Due: none → Sat 4 Jul"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That((await context.Tasks.FindAsync(task.Id))!.Status).IsEqualTo(WorkTaskStatus.Done);
    }

    [Test]
    public async Task The_due_time_is_disabled_until_there_is_a_due_date()
    {
        using var context = new AppTestContext();
        var task = await context.Tasks.CreateAsync("Mow the lawn");
        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, task.Id));

        await Assert.That(page.Find("#task-due-time").HasAttribute("disabled")).IsTrue();
        page.Find("#task-due-date").Change("2026-07-04");
        await Assert.That(page.Find("#task-due-time").HasAttribute("disabled")).IsFalse();
    }

    [Test]
    public async Task The_task_page_moves_a_task_into_an_area()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var task = await context.Tasks.CreateAsync("Mow the lawn");
        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, task.Id));

        page.Find("#task-area").Change(home.Id.ToString());
        page.Find("#task-form").Submit();

        await Assert.That(page.FindAll(".activity .content").Last().TextContent.Trim()).IsEqualTo("Area: none → Home");
    }

    [Test]
    public async Task Deleting_a_task_goes_to_all_tasks_with_an_undo_toast_that_restores_it()
    {
        using var context = new AppTestContext();
        var task = await context.Tasks.CreateAsync("Mow the lawn");
        var layout = context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<TaskPage>(new Dictionary<string, object?> { ["Id"] = task.Id })));

        layout.Find("#task-form button.danger").Click();

        await Assert.That(await context.Tasks.ListAsync()).IsEmpty();
        await Assert.That(context.CurrentUri).EndsWith("/tasks");
        await Assert.That(layout.Find(".toast").TextContent).Contains("“Mow the lawn” moved to the trash");

        layout.Find(".toast-action").Click();

        await Assert.That((await context.Tasks.ListAsync()).Single().Title).IsEqualTo("Mow the lawn");
        await Assert.That(layout.FindAll(".toast")).IsEmpty();
    }

    [Test]
    public async Task A_toast_goes_away_by_itself()
    {
        using var context = new AppTestContext();
        var toaster = context.Render<Toaster>();
        var toasts = context.Services.GetService(typeof(ToastService)) as ToastService;

        await toaster.InvokeAsync(() => toasts!.Show("Done"));
        await Assert.That(toaster.Find(".toast").TextContent).Contains("Done");

        context.Time.Advance(ToastService.ShowFor);

        toaster.WaitForState(() => toaster.FindAll(".toast").Count == 0);
        await Assert.That(toaster.FindAll(".toast")).IsEmpty();
    }

    [Test]
    public async Task A_conflicting_save_says_so_and_reload_shows_the_latest()
    {
        using var context = new AppTestContext();
        var task = await context.Tasks.CreateAsync("Mow the lawn");
        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, task.Id));
        context.TaskStore.ChangeElsewhere(task.Id);

        page.Find("#task-title").Change("Mow the back lawn");
        page.Find("#task-form").Submit();

        await Assert.That(page.Find("[role=alert]").TextContent).Contains("changed somewhere else");
        page.Find("[role=alert] button").Click();
        await Assert.That(page.Find("#task-title").GetAttribute("value")).IsEqualTo("Mow the lawn");
    }

    [Test]
    public async Task An_area_page_lists_its_own_tasks_and_adds_into_the_area()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Tasks.CreateAsync("Elsewhere");
        await context.Tasks.CreateAsync("Mow the lawn", home.Id);
        var page = context.Render<PageView>(parameters => parameters.Add(p => p.AreaId, home.Id));

        await Assert.That(page.FindAll(".task-row a").Select(link => link.TextContent)).IsEquivalentTo(["Mow the lawn"]);

        page.Find("section[aria-labelledby=tasks-heading] input").Change("Fix the gate");
        page.Find("section[aria-labelledby=tasks-heading] form").Submit();

        await Assert.That(page.FindAll(".task-row a").Select(link => link.TextContent)).IsEquivalentTo(["Mow the lawn", "Fix the gate"]);
        await Assert.That((await context.Tasks.ListAsync(home.Id)).Count).IsEqualTo(2);
    }

    [Test]
    public async Task The_task_page_adds_subtasks_and_ticks_them_off()
    {
        using var context = new AppTestContext();
        var parent = await context.Tasks.CreateAsync("Paint the shed");
        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, parent.Id));

        page.Find("#new-subtask").Change("Buy paint");
        page.Find("#new-subtask").Closest("form")!.Submit();
        await Assert.That(page.Find(".subtask-list a").TextContent).IsEqualTo("Buy paint");
        await Assert.That(page.Find(".subtask-list input").GetAttribute("aria-label")).IsEqualTo("Done: Buy paint");

        page.Find(".subtask-list input").Click();

        await Assert.That((await context.Tasks.GetSubtasksAsync(parent)).Single().Status).IsEqualTo(WorkTaskStatus.Done);
        await Assert.That(page.FindAll(".subtask-list .closed")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Completing_a_parent_with_open_subtasks_asks_and_complete_all_does_it()
    {
        using var context = new AppTestContext();
        var parent = await context.Tasks.CreateAsync("Paint the shed");
        await context.Tasks.CreateSubtaskAsync(parent, "Buy paint");
        await context.Tasks.CreateSubtaskAsync(parent, "Prime");
        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, parent.Id));

        page.Find("#task-status").Change(WorkTaskStatus.Done.ToString());
        page.Find("#task-form").Submit();

        await Assert.That(page.Find("#confirm-complete-text").TextContent.Trim()).IsEqualTo("This task has 2 open subtasks. Complete them all too?");
        await Assert.That((await context.Tasks.FindAsync(parent.Id))!.Status).IsEqualTo(WorkTaskStatus.ToDo);

        page.FindAll(".message button").Single(button => button.TextContent.Trim() == "Complete all").Click();

        await Assert.That((await context.Tasks.FindAsync(parent.Id))!.Status).IsEqualTo(WorkTaskStatus.Done);
        await Assert.That((await context.Tasks.GetSubtasksAsync(parent)).All(task => task.Status == WorkTaskStatus.Done)).IsTrue();
        await Assert.That(page.FindAll(".message")).IsEmpty();
    }

    [Test]
    public async Task Declining_leaves_the_parent_open()
    {
        using var context = new AppTestContext();
        var parent = await context.Tasks.CreateAsync("Paint the shed");
        await context.Tasks.CreateSubtaskAsync(parent, "Buy paint");
        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, parent.Id));

        page.Find("#task-status").Change(WorkTaskStatus.Done.ToString());
        page.Find("#task-form").Submit();
        page.FindAll(".message button").Single(button => button.TextContent.Trim() == "Keep the task open").Click();

        await Assert.That((await context.Tasks.FindAsync(parent.Id))!.Status).IsEqualTo(WorkTaskStatus.ToDo);
        await Assert.That((await context.Tasks.GetSubtasksAsync(parent)).Single().Status).IsEqualTo(WorkTaskStatus.ToDo);
        await Assert.That(page.Find("#task-status").GetAttribute("value")).IsEqualTo(WorkTaskStatus.ToDo.ToString());
        await Assert.That(page.FindAll(".message")).IsEmpty();
    }

    [Test]
    public async Task A_subtask_page_links_to_its_parent_and_keeps_its_parents_area()
    {
        using var context = new AppTestContext();
        var parent = await context.Tasks.CreateAsync("Paint the shed");
        var subtask = await context.Tasks.CreateSubtaskAsync(parent, "Buy paint");

        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, subtask.Id));

        await Assert.That(page.Find(".breadcrumbs a").TextContent).IsEqualTo("Paint the shed");
        await Assert.That(page.Find("#task-area").HasAttribute("disabled")).IsTrue();
        await Assert.That(page.FindAll("#subtasks-heading")).IsEmpty();
    }

    [Test]
    [Arguments(false, "Home (archived)", "This task's area is archived, so the task doesn't show in task lists.")]
    [Arguments(true, "Home (deleted)", "This task's area is deleted, so the task doesn't show in task lists.")]
    public async Task A_task_in_a_hidden_area_names_the_area_and_says_why(bool delete, string option, string hint)
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var task = await context.Tasks.CreateAsync("Mow the lawn", home.Id);
        await (delete ? context.Areas.DeleteAsync(home) : context.Areas.ArchiveAsync(home));

        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, task.Id));

        var selected = page.Find("#task-area").GetAttribute("value");
        await Assert.That(selected).IsEqualTo(home.Id.ToString());
        await Assert.That(page.Find($"#task-area option[value='{home.Id}']").TextContent).IsEqualTo(option);
        await Assert.That(page.Find("#task-area-hint").TextContent).IsEqualTo(hint);
        await Assert.That(page.Find("#task-area").GetAttribute("aria-describedby")).IsEqualTo("task-area-hint");

        // Other changes still save, leaving the task in its area.
        page.Find("#task-title").Change("Mow the back lawn");
        page.Find("#task-form").Submit();

        var saved = (await context.Tasks.FindAsync(task.Id))!;
        await Assert.That(saved.Title).IsEqualTo("Mow the back lawn");
        await Assert.That(saved.AreaId).IsEqualTo(home.Id);
    }

    [Test]
    public async Task The_ring_completes_the_task_at_once_and_keeps_unsaved_changes()
    {
        using var context = new AppTestContext();
        var task = await context.Tasks.CreateAsync("Mow the lawn");
        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, task.Id));

        page.Find("#task-title").Change("Mow the back lawn");
        page.Find("#task-notes").Change("Not when it's wet.");
        page.Find("input.ring").Click();

        var saved = (await context.Tasks.FindAsync(task.Id))!;
        await Assert.That(saved.Status).IsEqualTo(WorkTaskStatus.Done);
        await Assert.That(saved.Title).IsEqualTo("Mow the lawn");
        await Assert.That(page.Find("input.ring").HasAttribute("checked")).IsTrue();
        await Assert.That(page.Find("#task-status").GetAttribute("value")).IsEqualTo(WorkTaskStatus.Done.ToString());
        await Assert.That(page.Find("#task-title").GetAttribute("value")).IsEqualTo("Mow the back lawn");

        // The changes can then be saved, without a conflict.
        page.Find("#task-form").Submit();

        saved = (await context.Tasks.FindAsync(task.Id))!;
        await Assert.That(saved.Title).IsEqualTo("Mow the back lawn");
        await Assert.That(saved.Notes).IsEqualTo("Not when it's wet.");
        await Assert.That(saved.Status).IsEqualTo(WorkTaskStatus.Done);

        page.Find("input.ring").Click();
        await Assert.That((await context.Tasks.FindAsync(task.Id))!.Status).IsEqualTo(WorkTaskStatus.ToDo);
    }

    [Test]
    [Arguments("Complete all", WorkTaskStatus.Done)]
    [Arguments("Keep the task open", WorkTaskStatus.ToDo)]
    public async Task The_ring_asks_about_open_subtasks_and_keeps_unsaved_changes(string answer, WorkTaskStatus expected)
    {
        using var context = new AppTestContext();
        var parent = await context.Tasks.CreateAsync("Paint the shed");
        await context.Tasks.CreateSubtaskAsync(parent, "Buy paint");
        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, parent.Id));

        page.Find("#task-notes").Change("Green.");
        page.Find("input.ring").Click();
        page.FindAll(".message button").Single(button => button.TextContent.Trim() == answer).Click();

        var saved = (await context.Tasks.FindAsync(parent.Id))!;
        await Assert.That(saved.Status).IsEqualTo(expected);
        await Assert.That(saved.Notes).IsEqualTo("");
        await Assert.That((await context.Tasks.GetSubtasksAsync(parent)).Single().Status).IsEqualTo(expected);
        await Assert.That(page.Find("#task-notes").GetAttribute("value")).IsEqualTo("Green.");
        await Assert.That(page.FindAll(".message")).IsEmpty();
    }

    [Test]
    public async Task The_task_page_has_one_heading_and_its_title_field_saves_with_the_form()
    {
        using var context = new AppTestContext();
        var task = await context.Tasks.CreateAsync("Mow the lawn");
        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, task.Id));

        await Assert.That(page.FindAll("h1").Single().TextContent).IsEqualTo("Mow the lawn");
        await Assert.That(page.Find("#task-title").GetAttribute("form")).IsEqualTo(page.Find("#task-form").Id);
    }
}
