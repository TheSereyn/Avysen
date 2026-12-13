using Avysen.Core.Captures;
using Avysen.Core.Pages;
using Avysen.Core.Tasks;
using Avysen.UI.Captures;
using Avysen.UI.Layout;
using Avysen.UI.Tasks;
using Bunit;
using TUnit.Assertions.Enums;

namespace Avysen.UI.Tests.Captures;

// The test clock starts at 10:00 in London on Wednesday 1 July 2026.
public class InboxPageTests
{
    [Test]
    public async Task An_empty_inbox_says_so()
    {
        using var context = new AppTestContext();

        var page = context.Render<InboxPage>();

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("Inbox");
        await Assert.That(page.Find(".empty-state p").TextContent).IsEqualTo("Nothing to process. New captures land here.");
    }

    [Test]
    public async Task Lists_new_captures_oldest_first_with_their_text_link_and_time()
    {
        using var context = new AppTestContext();
        await context.Captures.CaptureAsync("Ring the garage\nabout the MOT");
        await context.Captures.CaptureAsync("Read this", "https://example.com/article");
        var done = await context.Captures.CaptureAsync("Already handled");
        await context.Captures.DiscardAsync(done);

        var page = context.Render<InboxPage>();

        await Assert.That(page.FindAll(".capture .text").Select(text => text.TextContent)).IsEquivalentTo(["Ring the garage\nabout the MOT", "Read this"], CollectionOrdering.Matching);
        var link = page.Find(".capture .link a");
        await Assert.That(link.GetAttribute("href")).IsEqualTo("https://example.com/article");
        await Assert.That(link.GetAttribute("target")).IsEqualTo("_blank");
        await Assert.That(link.GetAttribute("rel")).IsEqualTo("noopener noreferrer");
        await Assert.That(page.FindAll(".capture-list time")[0].Children.Select(part => part.TextContent)).IsEquivalentTo(["1 Jul", "10:00"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Adds_a_capture_from_the_form()
    {
        using var context = new AppTestContext();
        var page = context.Render<InboxPage>();

        page.Find("#capture-text").Change("Buy a birthday card");
        page.FindAll("#capture-text-form button").Single(button => button.TextContent.Trim() == "Add a link").Click();
        page.Find("#capture-link").Change("https://example.com/cards");
        page.Find("#capture-text-form").Submit();

        var capture = (await context.Captures.ListInboxAsync()).Single();
        await Assert.That(capture.Text).IsEqualTo("Buy a birthday card");
        await Assert.That(capture.Link).IsEqualTo("https://example.com/cards");
        await Assert.That(page.Find(".capture .text").TextContent).IsEqualTo("Buy a birthday card");
        await Assert.That(page.Find("#capture-text").GetAttribute("value")).IsEqualTo("");
        await Assert.That(page.FindAll("#capture-link")).IsEmpty();
    }

    [Test]
    public async Task The_link_shows_when_asked_for_and_is_forgotten_when_put_away()
    {
        using var context = new AppTestContext();
        var page = context.Render<InboxPage>();
        await Assert.That(page.FindAll("#capture-link")).IsEmpty();

        page.Find("#capture-text-form button[aria-expanded=false]").Click();
        page.Find("#capture-link").Change("https://example.com/cards");
        await Assert.That(page.Find("#capture-link").GetAttribute("form")).IsEqualTo("capture-text-form");

        page.Find("#capture-text-form button[aria-expanded=true]").Click();
        page.Find("#capture-text").Change("Buy a birthday card");
        page.Find("#capture-text-form").Submit();

        await Assert.That((await context.Captures.ListInboxAsync()).Single().Link).IsNull();
    }

    [Test]
    public async Task Says_why_a_capture_was_refused()
    {
        using var context = new AppTestContext();
        var page = context.Render<InboxPage>();

        page.Find("#capture-text").Change("Read this");
        page.FindAll("#capture-text-form button").Single(button => button.TextContent.Trim() == "Add a link").Click();
        page.Find("#capture-link").Change("example.com");
        page.Find("#capture-text-form").Submit();

        await Assert.That(page.Find("[role=alert]").TextContent.Trim()).IsEqualTo("A link must be a web address starting with http:// or https://.");
        await Assert.That(await context.Captures.ListInboxAsync()).IsEmpty();
    }

    [Test]
    public async Task Making_a_task_creates_it_with_an_area_and_date_and_takes_the_capture_out_of_the_inbox()
    {
        using var context = new AppTestContext();
        var area = await context.Areas.CreateAsync("Car");
        var capture = await context.Captures.CaptureAsync("Ring the garage about the MOT\nbefore the end of the month");
        var layout = RenderInLayout(context);

        layout.Find("button[aria-label='Make a task from Ring the garage about the MOT']").Click();
        var form = layout.Find("form[role=group]");
        await Assert.That(form.GetAttribute("aria-label")).IsEqualTo("Make a task from Ring the garage about the MOT");
        await Assert.That(layout.Find("#process-title").GetAttribute("value")).IsEqualTo("Ring the garage about the MOT");
        layout.Find("#process-title").Change("Book the MOT");
        layout.Find("#process-area").Change(area.Id.ToString());
        layout.Find("#process-due").Change("2026-07-10");
        layout.Find("form[role=group]").Submit();

        var task = (await context.Tasks.ListAsync()).Single();
        await Assert.That(task.Title).IsEqualTo("Book the MOT");
        await Assert.That(task.AreaId).IsEqualTo(area.Id);
        await Assert.That(task.DueDate).IsEqualTo(new DateOnly(2026, 7, 10));
        await Assert.That((await context.Captures.FindAsync(capture.Id))!.State).IsEqualTo(CaptureState.Processed);
        await Assert.That(layout.FindAll(".capture-list li")).IsEmpty();
        await Assert.That(layout.Find(".toast").TextContent).Contains("Task created: “Book the MOT”");

        layout.Find(".toast-action").Click();
        await Assert.That(context.CurrentUri).EndsWith($"/tasks/{task.Id}");
    }

    [Test]
    public async Task Making_a_page_creates_it_with_an_area_and_the_rest_of_the_text_and_takes_the_capture_out_of_the_inbox()
    {
        using var context = new AppTestContext();
        var area = await context.Areas.CreateAsync("Home");
        var capture = await context.Captures.CaptureAsync("Fence repair\nPosts are rotten at the base.");
        var layout = RenderInLayout(context);

        layout.Find("button[aria-label='Make a page from Fence repair']").Click();
        await Assert.That(layout.Find("form[role=group]").GetAttribute("aria-label")).IsEqualTo("Make a page from Fence repair");
        await Assert.That(layout.Find("#process-title").GetAttribute("value")).IsEqualTo("Fence repair");
        await Assert.That(layout.FindAll("#process-due")).IsEmpty();
        layout.Find("#process-area").Change(area.Id.ToString());
        layout.FindAll("form[role=group] button").Single(button => button.TextContent.Trim() == "Create page").Click();

        var page = (await context.PageStore.ListAsync()).Single();
        await Assert.That(page.Title).IsEqualTo("Fence repair");
        await Assert.That((await context.Pages.ListAreasAsync(page)).Select(pageArea => (pageArea.Area.Id, pageArea.State)))
            .IsEquivalentTo([(area.Id, AreaPageState.Added)]);
        await Assert.That((await context.PageStore.FindContentAsync(page.Id))!.Json).Contains("Posts are rotten at the base.");
        await Assert.That((await context.Captures.FindAsync(capture.Id))!.State).IsEqualTo(CaptureState.Processed);
        await Assert.That(await context.Tasks.ListAsync()).IsEmpty();
        await Assert.That(layout.FindAll(".capture-list li")).IsEmpty();
        await Assert.That(layout.Find(".toast").TextContent).Contains("Page created: “Fence repair”");

        layout.Find(".toast-action").Click();
        await Assert.That(context.CurrentUri).EndsWith($"/pages/{page.Id}");
    }

    [Test]
    public async Task A_page_without_a_title_is_not_created()
    {
        using var context = new AppTestContext();
        await context.Captures.CaptureAsync("Fence repair");
        var inbox = context.Render<InboxPage>();

        inbox.Find("button[aria-label='Make a page from Fence repair']").Click();
        inbox.Find("#process-title").Change(" ");
        inbox.Find("form[role=group]").Submit();

        await Assert.That(inbox.Find("[role=alert]").TextContent.Trim()).IsEqualTo("A page needs a title.");
        await Assert.That(inbox.FindAll("form[role=group]").Count).IsEqualTo(1);
        await Assert.That(await context.PageStore.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Cancelling_closes_the_form_without_creating_a_task()
    {
        using var context = new AppTestContext();
        await context.Captures.CaptureAsync("Ring the garage");
        var page = context.Render<InboxPage>();

        page.Find("button[aria-label='Make a task from Ring the garage']").Click();
        page.FindAll("form[role=group] button").Single(button => button.TextContent.Trim() == "Cancel").Click();

        await Assert.That(page.FindAll("form[role=group]")).IsEmpty();
        await Assert.That(await context.Tasks.ListAsync()).IsEmpty();
        await Assert.That(page.FindAll(".capture-list li").Count).IsEqualTo(1);
    }

    [Test]
    public async Task A_task_without_a_title_is_not_created()
    {
        using var context = new AppTestContext();
        await context.Captures.CaptureAsync("Ring the garage");
        var page = context.Render<InboxPage>();

        page.Find("button[aria-label='Make a task from Ring the garage']").Click();
        page.Find("#process-title").Change(" ");
        page.Find("form[role=group]").Submit();

        await Assert.That(page.Find("[role=alert]").TextContent.Trim()).IsEqualTo("A task needs a title.");
        await Assert.That(page.FindAll("form[role=group]").Count).IsEqualTo(1);
        await Assert.That(await context.Tasks.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Discarding_removes_the_capture_with_an_undo_toast_that_brings_it_back()
    {
        using var context = new AppTestContext();
        var capture = await context.Captures.CaptureAsync("Maybe learn the ukulele");
        var layout = RenderInLayout(context);

        layout.Find("button[aria-label='Discard Maybe learn the ukulele']").Click();

        await Assert.That((await context.Captures.FindAsync(capture.Id))!.State).IsEqualTo(CaptureState.Discarded);
        await Assert.That(layout.FindAll(".capture-list li")).IsEmpty();
        await Assert.That(layout.Find(".toast").TextContent).Contains("Discarded");

        layout.Find(".toast-action").Click();

        await Assert.That((await context.Captures.FindAsync(capture.Id))!.State).IsEqualTo(CaptureState.New);
        layout.WaitForAssertion(() => layout.Find(".capture .text").MarkupMatches("<p class=\"text\">Maybe learn the ukulele</p>"));
    }

    [Test]
    public async Task A_capture_changed_elsewhere_is_not_overwritten()
    {
        using var context = new AppTestContext();
        var capture = await context.Captures.CaptureAsync("Ring the garage");
        var page = context.Render<InboxPage>();
        context.CaptureStore.ChangeElsewhere(capture.Id);

        page.Find("button[aria-label='Discard Ring the garage']").Click();

        await Assert.That(page.Find("[role=alert]").TextContent.Trim()).IsEqualTo("This capture was changed somewhere else, so it wasn't discarded. The Inbox now shows the latest.");
        await Assert.That((await context.Captures.FindAsync(capture.Id))!.State).IsEqualTo(CaptureState.New);
    }

    [Test]
    public async Task A_task_made_from_a_capture_shows_its_origin()
    {
        using var context = new AppTestContext();
        var capture = await context.Captures.CaptureAsync("Ring the garage\nabout the MOT", "https://example.com/mot");
        var task = await context.Captures.ProcessIntoTaskAsync(capture,
            new TaskDetails("Book the MOT", "", WorkTaskStatus.ToDo, Priority.None, null, null, null));

        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, task.Id));

        await Assert.That(page.Find("#origin-heading").TextContent.Trim()).IsEqualTo("Origin");
        await Assert.That(page.Find("blockquote .text").TextContent).IsEqualTo("Ring the garage\nabout the MOT");
        await Assert.That(page.Find("blockquote a").GetAttribute("href")).IsEqualTo("https://example.com/mot");
    }

    [Test]
    public async Task A_task_made_another_way_has_no_origin_section()
    {
        using var context = new AppTestContext();
        var task = await context.Tasks.CreateAsync("Book the MOT");

        var page = context.Render<TaskPage>(parameters => parameters.Add(p => p.Id, task.Id));

        await Assert.That(page.FindAll("#origin-heading")).IsEmpty();
    }

    private static IRenderedComponent<MainLayout> RenderInLayout(AppTestContext context) =>
        context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<InboxPage>()));
}
