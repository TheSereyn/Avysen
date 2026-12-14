using Avysen.Core.Tasks;
using Avysen.UI.Layout;
using Avysen.UI.Tasks;
using Avysen.UI.Tasks.Views;
using Bunit;
using TUnit.Assertions.Enums;

namespace Avysen.UI.Tests.Tasks;

// The test clock starts at 10:00 in London on Wednesday 1 July 2026.
public class TaskViewTests
{
    private static readonly DateOnly _today = new(2026, 7, 1);

    [Test]
    public async Task Today_lists_open_overdue_tasks_then_those_due_today_under_headings()
    {
        using var context = new AppTestContext();
        await AddAsync(context, "Overdue", _today.AddDays(-2));
        await AddAsync(context, "Due today", _today);
        await AddAsync(context, "Done today", _today, WorkTaskStatus.Done);
        await AddAsync(context, "Tomorrow", _today.AddDays(1));
        await AddAsync(context, "Undated", null);

        var page = context.Render<TodayPage>();

        await Assert.That(Titles(page)).IsEquivalentTo(["Overdue", "Due today"], CollectionOrdering.Matching);
        await Assert.That(Headings(page)).IsEquivalentTo(["Overdue", "Today"], CollectionOrdering.Matching);
        await Assert.That(page.Find(".overdue").TextContent.Trim()).IsEqualTo("Overdue: 29 Jun");
        await Assert.That(page.Find(".overdue .visually-hidden").TextContent).IsEqualTo("Overdue: ");
    }

    [Test]
    public async Task Today_shows_the_date_and_counts_what_is_due_and_overdue()
    {
        using var context = new AppTestContext();
        var page = context.Render<TodayPage>();
        await Assert.That(page.FindAll(".summary")).IsEmpty();
        await Assert.That(page.FindAll("header time span").Select(part => part.TextContent)).IsEquivalentTo(["1", "Wednesday", "July"], CollectionOrdering.Matching);

        await AddAsync(context, "Due today", _today);
        await Assert.That(context.Render<TodayPage>().Find(".summary").TextContent).IsEqualTo("1 due");

        await AddAsync(context, "Overdue", _today.AddDays(-1));
        await AddAsync(context, "Also overdue", _today.AddDays(-2));
        await Assert.That(context.Render<TodayPage>().Find(".summary").TextContent).IsEqualTo("1 due, 2 overdue");
    }

    [Test]
    public async Task A_row_says_what_its_task_is_like()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Tasks.CreateAsync(new TaskDetails("Fit the shelf", "", WorkTaskStatus.InProgress, Priority.High, null, null, home.Id));
        await context.Tasks.CreateAsync(new TaskDetails("Sand the door", "", WorkTaskStatus.Cancelled, Priority.None, _today.AddDays(-1), null, null));

        var page = context.Render<AllTasksPage>();

        var shelf = page.FindAll(".task-row")[0];
        await Assert.That(shelf.QuerySelectorAll(".details > span").Select(detail => detail.TextContent.Trim())).IsEquivalentTo(["Home", "In progress", "High priority"], CollectionOrdering.Matching);
        await Assert.That(shelf.QuerySelector(".margin")!.TextContent.Trim()).IsEmpty();

        // A cancelled task can't be overdue, completed or put off.
        var door = page.FindAll(".task-row")[1];
        await Assert.That(door.QuerySelector(".closed")).IsNotNull();
        await Assert.That(door.QuerySelector(".overdue")).IsNull();
        await Assert.That(door.QuerySelector("input")!.HasAttribute("disabled")).IsTrue();
        await Assert.That(door.QuerySelectorAll("button")).IsEmpty();
    }

    [Test]
    public async Task Upcoming_groups_everything_after_today_into_the_next_7_days_and_later()
    {
        using var context = new AppTestContext();
        await AddAsync(context, "Due today", _today);
        await AddAsync(context, "Tomorrow", _today.AddDays(1));
        await AddAsync(context, "Next month", _today.AddDays(30));

        var page = context.Render<UpcomingPage>();

        await Assert.That(Headings(page)).IsEquivalentTo(["Next 7 days", "Later"], CollectionOrdering.Matching);
        await Assert.That(Titles(page)).IsEquivalentTo(["Tomorrow", "Next month"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Overdue_and_waiting_show_only_their_tasks()
    {
        using var context = new AppTestContext();
        await AddAsync(context, "Overdue", _today.AddDays(-1));
        await AddAsync(context, "Waiting on a reply", null, WorkTaskStatus.Waiting);
        await AddAsync(context, "Due today", _today);

        await Assert.That(Titles(context.Render<OverduePage>())).IsEquivalentTo(["Overdue"]);
        await Assert.That(Titles(context.Render<WaitingPage>())).IsEquivalentTo(["Waiting on a reply"]);
    }

    [Test]
    public async Task All_tasks_groups_top_level_tasks_by_status()
    {
        using var context = new AppTestContext();
        var parent = await AddAsync(context, "Paint the shed", null);
        await context.Tasks.CreateSubtaskAsync(parent, "Buy paint");
        await AddAsync(context, "Filed", null, WorkTaskStatus.Done);

        var page = context.Render<AllTasksPage>();

        await Assert.That(Headings(page)).IsEquivalentTo(["To do", "Done"], CollectionOrdering.Matching);
        await Assert.That(Titles(page)).IsEquivalentTo(["Paint the shed", "Filed"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Completing_from_the_list_removes_the_task_with_an_undo_toast_that_brings_it_back()
    {
        using var context = new AppTestContext();
        await AddAsync(context, "Call the bank", _today);
        var layout = RenderInLayout<TodayPage>(context);

        layout.Find("input[aria-label='Done: Call the bank']").Click();

        await Assert.That(Titles(layout)).IsEmpty();
        await Assert.That(layout.Find(".toast").TextContent).Contains("Completed: “Call the bank”");

        layout.Find(".toast-action").Click();

        await Assert.That(Titles(layout)).IsEquivalentTo(["Call the bank"]);
    }

    [Test]
    public async Task Rescheduling_to_tomorrow_moves_it_out_of_today_and_undo_moves_it_back()
    {
        using var context = new AppTestContext();
        await AddAsync(context, "Call the bank", _today);
        var layout = RenderInLayout<TodayPage>(context);

        layout.Find("button[aria-label='Reschedule Call the bank']").Click();
        layout.FindAll(".below button").Single(button => button.TextContent.Trim() == "Tomorrow").Click();

        await Assert.That(Titles(layout)).IsEmpty();
        await Assert.That((await context.Tasks.ListAsync()).Single().DueDate).IsEqualTo(_today.AddDays(1));
        await Assert.That(layout.Find(".toast").TextContent).Contains("Due Thu 2 Jul");

        layout.Find(".toast-action").Click();

        await Assert.That((await context.Tasks.ListAsync()).Single().DueDate).IsEqualTo(_today);
        await Assert.That(Titles(layout)).IsEquivalentTo(["Call the bank"]);
    }

    [Test]
    public async Task Rescheduling_to_a_picked_date_or_no_date()
    {
        using var context = new AppTestContext();
        await AddAsync(context, "Renew passport", _today);
        var page = context.Render<AllTasksPage>();

        page.Find("button[aria-label='Reschedule Renew passport']").Click();
        page.Find("input[aria-label='New due date']").Change("2026-08-14");
        page.Find(".below form").Submit();
        await Assert.That((await context.Tasks.ListAsync()).Single().DueDate).IsEqualTo(new DateOnly(2026, 8, 14));

        page.Find("button[aria-label='Reschedule Renew passport']").Click();
        page.FindAll(".below button").Single(button => button.TextContent.Trim() == "No date").Click();
        await Assert.That((await context.Tasks.ListAsync()).Single().DueDate).IsNull();
    }

    [Test]
    public async Task Next_week_is_the_coming_monday()
    {
        using var context = new AppTestContext();
        await AddAsync(context, "Plan the week", _today);
        var page = context.Render<TodayPage>();

        page.Find("button[aria-label='Reschedule Plan the week']").Click();
        page.FindAll(".below button").Single(button => button.TextContent.Trim() == "Next week").Click();

        await Assert.That((await context.Tasks.ListAsync()).Single().DueDate).IsEqualTo(new DateOnly(2026, 7, 6));
    }

    [Test]
    public async Task Snoozing_an_overdue_task_for_a_day_makes_it_due_tomorrow()
    {
        using var context = new AppTestContext();
        await AddAsync(context, "Water plants", _today.AddDays(-3));
        var page = context.Render<OverduePage>();

        page.Find("button[aria-label='Snooze Water plants']").Click();
        page.FindAll(".below button").Single(button => button.TextContent.Trim() == "1 day").Click();

        await Assert.That(Titles(page)).IsEmpty();
        await Assert.That((await context.Tasks.ListAsync()).Single().DueDate).IsEqualTo(_today.AddDays(1));
    }

    [Test]
    public async Task Completing_a_parent_with_open_subtasks_from_the_list_asks_first()
    {
        using var context = new AppTestContext();
        var parent = await AddAsync(context, "Paint the shed", _today);
        await context.Tasks.CreateSubtaskAsync(parent, "Buy paint");
        var page = context.Render<TodayPage>();

        page.Find("input[aria-label='Done: Paint the shed']").Click();

        await Assert.That(page.Find(".below .content").FirstChild!.TextContent.Trim()).IsEqualTo("1 open subtask. Complete it too?");
        await Assert.That((await context.Tasks.FindAsync(parent.Id))!.Status).IsEqualTo(WorkTaskStatus.ToDo);

        page.FindAll(".below button").Single(button => button.TextContent.Trim() == "Complete all").Click();

        await Assert.That((await context.Tasks.FindAsync(parent.Id))!.Status).IsEqualTo(WorkTaskStatus.Done);
        await Assert.That((await context.Tasks.GetSubtasksAsync(parent)).Single().Status).IsEqualTo(WorkTaskStatus.Done);
    }

    [Test]
    public async Task A_refused_completion_leaves_the_ring_open()
    {
        using var context = new AppTestContext();
        var parent = await AddAsync(context, "Paint the shed", _today);
        await context.Tasks.CreateSubtaskAsync(parent, "Buy paint");
        var page = context.Render<TodayPage>();

        page.Find("input[aria-label='Done: Paint the shed']").Click();
        page.FindAll(".below button").Single(button => button.TextContent.Trim() == "Keep the task open").Click();

        var ring = page.Find("input[aria-label='Done: Paint the shed']");
        await Assert.That(ring.HasAttribute("checked")).IsFalse();
        // The browser doesn't tick the box itself, so it can't be left ticked.
        await Assert.That(ring.HasAttribute("blazor:onclick:preventdefault")).IsTrue();
    }

    [Test]
    public async Task Views_move_on_to_the_next_day_at_local_midnight()
    {
        using var context = new AppTestContext();
        await AddAsync(context, "Due tomorrow", _today.AddDays(1));
        var page = context.Render<TodayPage>();
        await Assert.That(Titles(page)).IsEmpty();

        // Midnight in London is 23:00 UTC in July.
        context.Time.SetUtcNow(new DateTimeOffset(2026, 7, 1, 23, 0, 0, TimeSpan.Zero));

        page.WaitForState(() => Titles(page).Count == 1);
        await Assert.That(Titles(page)).IsEquivalentTo(["Due tomorrow"]);
    }

    [Test]
    public async Task Long_lists_render_only_part_of_the_list()
    {
        using var context = new AppTestContext();
        for (var i = 0; i < 300; i++)
        {
            await AddAsync(context, $"Task {i}", _today);
        }

        var page = context.Render<TodayPage>();

        await Assert.That(page.FindAll(".task-row").Count).IsLessThan(300);
        // A script sizes the spacers and says which rows are in view, because the Content Security Policy blocks style attributes.
        await Assert.That(context.ListModule.Invocations["watch"]).Count().IsEqualTo(1);
        await Assert.That(page.FindAll("li[data-spacer]").Count).IsEqualTo(2);
        await Assert.That(page.FindAll("[style]")).IsEmpty();
    }

    [Test]
    public async Task Every_quick_action_is_a_named_button_or_field_reachable_by_keyboard()
    {
        using var context = new AppTestContext();
        await AddAsync(context, "Call the bank", _today);
        var page = context.Render<TodayPage>();
        page.Find("button[aria-label='Reschedule Call the bank']").Click();

        var controls = page.FindAll(".task-row input, .task-row button");
        await Assert.That(controls.Count).IsGreaterThan(6);
        foreach (var control in controls)
        {
            var name = control.GetAttribute("aria-label") ?? control.TextContent;
            await Assert.That(name.Trim()).IsNotEmpty();
            await Assert.That(control.GetAttribute("tabindex")).IsNull();
        }
    }

    private static IRenderedComponent<MainLayout> RenderInLayout<TPage>(AppTestContext context) where TPage : Microsoft.AspNetCore.Components.IComponent =>
        context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<TPage>()));

    private static List<string> Titles<T>(IRenderedComponent<T> component) where T : Microsoft.AspNetCore.Components.IComponent =>
        component.FindAll(".task-row .title").Select(link => link.TextContent).ToList();

    private static List<string> Headings<T>(IRenderedComponent<T> component) where T : Microsoft.AspNetCore.Components.IComponent =>
        component.FindAll("h2").Select(heading => heading.FirstChild!.TextContent.Trim()).ToList();

    private static Task<WorkTask> AddAsync(AppTestContext context, string title, DateOnly? due, WorkTaskStatus status = WorkTaskStatus.ToDo) =>
        context.Tasks.CreateAsync(new TaskDetails(title, "", status, Priority.None, due, null, null));
}
