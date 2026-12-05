using Avysen.Core.Tasks;
using Avysen.UI.Areas;
using Avysen.UI.Layout;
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

        var rows = page.FindAll(".task-list li");
        await Assert.That(rows.Count).IsEqualTo(2);
        await Assert.That(rows[0].TextContent).Contains("Mow the lawn");
        await Assert.That(rows[0].TextContent).Contains("Waiting");
        await Assert.That(rows[0].TextContent).Contains("High priority");
        await Assert.That(rows[0].TextContent).Contains("Due Fri 3 Jul 13:00");
        await Assert.That(rows[0].TextContent).Contains("Home");
        await Assert.That(rows[1].TextContent).Contains("Buy milk");
    }

    [Test]
    public async Task The_task_page_saves_changes_and_shows_them_in_the_activity()
    {
        using var context = new AppTestContext();
        var task = await context.Tasks.CreateAsync("Mow the lawn");
        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, task.Id));

        page.Find("#task-status").Change(WorkTaskStatus.Done.ToString());
        page.Find("#task-due-date").Change("2026-07-04");
        page.Find("form.task-form").Submit();

        await Assert.That(page.Find(".actions [role=status]").TextContent).IsEqualTo("Saved");
        var activity = page.FindAll(".activity li span").Select(entry => entry.TextContent).ToList();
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
        page.Find("form.task-form").Submit();

        await Assert.That(page.FindAll(".activity li span").Last().TextContent).IsEqualTo("Area: none → Home");
    }

    [Test]
    public async Task Deleting_a_task_goes_to_all_tasks_with_an_undo_toast_that_restores_it()
    {
        using var context = new AppTestContext();
        var task = await context.Tasks.CreateAsync("Mow the lawn");
        var layout = context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<TaskPage>(new Dictionary<string, object?> { ["Id"] = task.Id })));

        layout.Find("form.task-form button.danger").Click();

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
        page.Find("form.task-form").Submit();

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
        var page = context.Render<AreaPage>(parameters => parameters.Add(p => p.Id, home.Id));

        await Assert.That(page.FindAll(".task-list a").Select(link => link.TextContent)).IsEquivalentTo(["Mow the lawn"]);

        page.Find("section[aria-labelledby=tasks-heading] input").Change("Fix the gate");
        page.Find("section[aria-labelledby=tasks-heading] form").Submit();

        await Assert.That(page.FindAll(".task-list a").Select(link => link.TextContent)).IsEquivalentTo(["Mow the lawn", "Fix the gate"]);
        await Assert.That((await context.Tasks.ListAsync(home.Id)).Count).IsEqualTo(2);
    }
}
