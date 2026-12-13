using Avysen.Core.Areas;
using Avysen.Core.Captures;
using Avysen.Core.Pages;
using Avysen.Core.Records;
using Avysen.Core.Tasks;
using Avysen.Core.Tests.Areas;
using Avysen.Core.Tests.Pages;
using Avysen.Core.Tests.Tasks;
using Avysen.Core.Time;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Core.Tests.Captures;

public class CaptureServiceTests
{
    private readonly MemoryTaskStore _taskStore = new();
    private readonly MemoryAreaStore _areaStore = new();
    private readonly MemoryPageStore _pageStore = new();
    private readonly MemoryCaptureStore _store;
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly TaskService _tasks;
    private readonly CaptureService _captures;

    public CaptureServiceTests()
    {
        _time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/London"));
        _store = new MemoryCaptureStore(_taskStore, pages: _pageStore);
        var clock = new UserClock(_time);
        _tasks = new TaskService(_taskStore, _areaStore, clock);
        _captures = new CaptureService(_store, _tasks, new PageService(_pageStore, _areaStore, _time), clock);
    }

    [Test]
    public async Task Keeps_the_text_exactly_as_typed()
    {
        var capture = await _captures.CaptureAsync("  Ring the garage\n  about the MOT  ");

        await Assert.That((await _captures.ListInboxAsync()).Single().Text).IsEqualTo("  Ring the garage\n  about the MOT  ");
        await Assert.That(capture.State).IsEqualTo(CaptureState.New);
    }

    [Test]
    [Arguments("")]
    [Arguments("   \n ")]
    public async Task Refuses_empty_text(string text)
    {
        await Assert.That(() => _captures.CaptureAsync(text)).Throws<RuleException>().WithMessage("There's nothing to capture.");
    }

    [Test]
    public async Task Refuses_text_over_the_limit()
    {
        await Assert.That(() => _captures.CaptureAsync(new string('a', Capture.TextMaxLength + 1))).Throws<RuleException>();
        await Assert.That(await _captures.CaptureAsync(new string('a', Capture.TextMaxLength))).IsNotNull();
    }

    [Test]
    [Arguments(" https://example.com/page ", "https://example.com/page")]
    [Arguments("http://example.com", "http://example.com")]
    [Arguments("", null)]
    [Arguments(null, null)]
    public async Task Keeps_a_web_link(string? link, string? stored)
    {
        var capture = await _captures.CaptureAsync("Read this", link);

        await Assert.That(capture.Link).IsEqualTo(stored);
    }

    [Test]
    [Arguments("example.com")]
    [Arguments("file:///etc/passwd")]
    [Arguments("javascript:alert(1)")]
    public async Task Refuses_a_link_that_is_not_a_web_address(string link)
    {
        await Assert.That(() => _captures.CaptureAsync("Read this", link)).Throws<RuleException>();
        await Assert.That(await _captures.ListInboxAsync()).IsEmpty();
    }

    [Test]
    public async Task Processing_creates_the_task_and_marks_the_capture_processed()
    {
        var capture = await _captures.CaptureAsync("Ring the garage about the MOT");
        _time.Advance(TimeSpan.FromHours(1));

        var task = await _captures.ProcessIntoTaskAsync(capture, Details("Book the MOT"));

        await Assert.That((await _tasks.FindAsync(task.Id))!.Title).IsEqualTo("Book the MOT");
        await Assert.That(capture.State).IsEqualTo(CaptureState.Processed);
        await Assert.That(capture.ProcessedAt).IsEqualTo(_time.GetUtcNow());
        await Assert.That(await _captures.ListInboxAsync()).IsEmpty();
        await Assert.That((await _captures.FindOriginAsync(task))!.Text).IsEqualTo("Ring the garage about the MOT");
    }

    [Test]
    public async Task A_task_that_breaks_a_rule_saves_nothing()
    {
        var capture = await _captures.CaptureAsync("Ring the garage");

        await Assert.That(() => _captures.ProcessIntoTaskAsync(capture, Details(" "))).Throws<RuleException>();

        await Assert.That(_taskStore.All).IsEmpty();
        await Assert.That(capture.State).IsEqualTo(CaptureState.New);
        await Assert.That((await _captures.ListInboxAsync()).Count).IsEqualTo(1);
    }

    [Test]
    public async Task A_failed_save_leaves_the_capture_as_it_was()
    {
        var capture = await _captures.CaptureAsync("Ring the garage");
        _store.FailNextSave = true;

        await Assert.That(() => _captures.ProcessIntoTaskAsync(capture, Details("Book the MOT"))).Throws<IOException>();

        await Assert.That(capture.State).IsEqualTo(CaptureState.New);
        await Assert.That(capture.ProcessedAt).IsNull();
        await Assert.That(_taskStore.All).IsEmpty();
    }

    [Test]
    public async Task A_capture_changed_elsewhere_is_a_conflict()
    {
        var capture = await _captures.CaptureAsync("Ring the garage");
        _store.ChangeElsewhere(capture.Id);

        await Assert.That(() => _captures.DiscardAsync(capture)).Throws<RecordConflictException>();
        await Assert.That(capture.State).IsEqualTo(CaptureState.New);
    }

    [Test]
    public async Task Only_a_new_capture_can_be_processed_or_discarded()
    {
        var capture = await _captures.CaptureAsync("Ring the garage");
        await _captures.DiscardAsync(capture);

        await Assert.That(() => _captures.ProcessIntoTaskAsync(capture, Details("Book the MOT"))).Throws<RuleException>();
        await Assert.That(() => _captures.DiscardAsync(capture)).Throws<RuleException>();
    }

    [Test]
    public async Task Restoring_puts_a_discarded_capture_back_in_the_inbox()
    {
        var capture = await _captures.CaptureAsync("Ring the garage");
        await Assert.That(() => _captures.RestoreAsync(capture)).Throws<RuleException>();

        await _captures.DiscardAsync(capture);
        await Assert.That(capture.ProcessedAt).IsEqualTo(_time.GetUtcNow());
        await _captures.RestoreAsync(capture);

        await Assert.That(capture.State).IsEqualTo(CaptureState.New);
        await Assert.That(capture.ProcessedAt).IsNull();
        await Assert.That((await _captures.ListInboxAsync()).Single().Id).IsEqualTo(capture.Id);
    }

    [Test]
    [Arguments("Ring the garage", "Ring the garage")]
    [Arguments("\n  Ring the garage  \nabout the MOT", "Ring the garage")]
    public async Task Suggests_the_first_line_as_the_title(string text, string title)
    {
        await Assert.That(CaptureService.SuggestTitle(new Capture { Text = text })).IsEqualTo(title);
    }

    [Test]
    public async Task Shortens_a_long_first_line_to_fit_a_title()
    {
        var title = CaptureService.SuggestTitle(new Capture { Text = new string('a', 600) });

        await Assert.That(title.Length).IsEqualTo(WorkTask.TitleMaxLength);
        await Assert.That(title).EndsWith("…");
    }

    [Test]
    public async Task A_capture_becomes_a_page_titled_from_its_first_line_with_the_rest_as_paragraphs()
    {
        var home = new Area { Name = "Home" };
        await _areaStore.AddAsync(home);
        var capture = await _captures.CaptureAsync("\n  Fence repair  \nPosts are rotten at the base.\r\n\nAsk for three quotes.", "https://example.com/fencing");

        var page = await _captures.ProcessIntoPageAsync(capture, CaptureService.SuggestTitle(capture), home.Id);

        var stored = (await _pageStore.FindAsync(page.Id))!;
        await Assert.That((stored.Title, stored.DocumentType)).IsEqualTo(("Fence repair", DocumentType.Note));
        var entry = _pageStore.AreaEntries.Single();
        await Assert.That((entry.AreaId, entry.PageId, entry.Kind)).IsEqualTo((home.Id, page.Id, AreaPageKind.Added));
        var document = PageService.ReadContent((await _pageStore.FindContentAsync(page.Id))!);
        await Assert.That(document.Content!.Select(paragraph => paragraph.Content!.Single().Text ?? "")).IsEquivalentTo(
            ["Posts are rotten at the base.", "Ask for three quotes.", "https://example.com/fencing"]);
        await Assert.That(document.Content![2].Content!.Single().Marks!.Single().Attrs!["href"].GetString()).IsEqualTo("https://example.com/fencing");
        await Assert.That(capture.State).IsEqualTo(CaptureState.Processed);
        await Assert.That(_store.Outputs.Single().Kind).IsEqualTo(CaptureOutputKind.Page);
        await Assert.That((await _captures.FindOriginAsync(page))!.Id).IsEqualTo(capture.Id);
        await Assert.That(await _captures.ListInboxAsync()).IsEmpty();
    }

    [Test]
    public async Task A_one_line_capture_becomes_an_empty_page()
    {
        var capture = await _captures.CaptureAsync("Holiday ideas");

        var page = await _captures.ProcessIntoPageAsync(capture, "Holiday ideas", null);

        await Assert.That(PageService.ReadContent((await _pageStore.FindContentAsync(page.Id))!).Content!.Single().Content).IsNull();
        await Assert.That(_pageStore.AreaEntries).IsEmpty();
    }

    [Test]
    public async Task A_page_for_an_area_that_is_gone_or_with_no_title_saves_nothing()
    {
        var capture = await _captures.CaptureAsync("Fence repair");

        await Assert.That(() => _captures.ProcessIntoPageAsync(capture, "Fence repair", Guid.CreateVersion7())).Throws<RuleException>();
        await Assert.That(() => _captures.ProcessIntoPageAsync(capture, "   ", null)).Throws<RuleException>();

        await Assert.That(capture.State).IsEqualTo(CaptureState.New);
        await Assert.That(await _pageStore.ListAsync()).IsEmpty();
        await Assert.That(_store.Outputs).IsEmpty();
    }

    [Test]
    public async Task A_failed_save_leaves_the_capture_new_and_one_already_processed_is_refused()
    {
        var capture = await _captures.CaptureAsync("Fence repair");
        _store.FailNextSave = true;

        await Assert.That(() => _captures.ProcessIntoPageAsync(capture, "Fence repair", null)).ThrowsException();
        await Assert.That(capture.State).IsEqualTo(CaptureState.New);
        await Assert.That(capture.ProcessedAt).IsNull();

        await _captures.ProcessIntoPageAsync(capture, "Fence repair", null);
        await Assert.That(() => _captures.ProcessIntoPageAsync(capture, "Fence repair", null)).Throws<RuleException>();
        await Assert.That(await _pageStore.ListAsync()).HasSingleItem();
    }

    private static TaskDetails Details(string title) =>
        new(title, "", WorkTaskStatus.ToDo, Priority.None, new DateOnly(2026, 7, 3), null, null);
}
