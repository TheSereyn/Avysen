using Avysen.Core.Captures;
using Avysen.Core.Records;
using Avysen.Core.Tasks;
using Avysen.Core.Tests.Areas;
using Avysen.Core.Tests.Tasks;
using Avysen.Core.Time;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Core.Tests.Captures;

public class CaptureServiceTests
{
    private readonly MemoryTaskStore _taskStore = new();
    private readonly MemoryCaptureStore _store;
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly TaskService _tasks;
    private readonly CaptureService _captures;

    public CaptureServiceTests()
    {
        _time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/London"));
        _store = new MemoryCaptureStore(_taskStore);
        var clock = new UserClock(_time);
        _tasks = new TaskService(_taskStore, new MemoryAreaStore(), clock);
        _captures = new CaptureService(_store, _tasks, clock);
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

    private static TaskDetails Details(string title) =>
        new(title, "", WorkTaskStatus.ToDo, Priority.None, new DateOnly(2026, 7, 3), null, null);
}
