using Avysen.UI.Captures;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Avysen.UI.Tests.Captures;

public class QuickCapturePageTests
{
    private const string CloseCapture = "avysen.closeCapture";
    private const string CaptureReady = "avysen.captureReady";

    [Test]
    public async Task Focuses_the_field_then_tells_the_shell_it_is_ready()
    {
        using var context = NewContext();

        var page = context.Render<QuickCapturePage>();

        await Assert.That(page.Find("#quick-capture").GetAttribute("aria-label")).IsEqualTo("Capture");
        context.JSInterop.VerifyFocusAsyncInvoke();
        context.JSInterop.VerifyInvoke(CaptureReady);
    }

    [Test]
    public async Task Enter_saves_the_text_to_the_inbox_then_empties_the_field_and_closes()
    {
        using var context = NewContext();
        var close = context.JSInterop.SetupVoid(CloseCapture);
        close.SetVoidResult();
        var page = context.Render<QuickCapturePage>();

        page.Find("#quick-capture").Input("  Ring the garage about the MOT ");
        page.Find("form").Submit();

        await Assert.That((await context.Captures.ListInboxAsync()).Single().Text).IsEqualTo("  Ring the garage about the MOT ");
        await Assert.That(page.Find("#quick-capture").GetAttribute("value")).IsEqualTo("");
        close.VerifyInvoke(CloseCapture);
    }

    [Test]
    public async Task Escape_closes_without_saving_and_empties_the_field()
    {
        using var context = NewContext();
        var close = context.JSInterop.SetupVoid(CloseCapture);
        close.SetVoidResult();
        var page = context.Render<QuickCapturePage>();

        page.Find("#quick-capture").Input("Never mind");
        page.Find("#quick-capture").KeyDown(new KeyboardEventArgs { Key = "Escape", Code = "Escape" });

        await Assert.That(await context.Captures.ListInboxAsync()).IsEmpty();
        await Assert.That(page.Find("#quick-capture").GetAttribute("value")).IsEqualTo("");
        close.VerifyInvoke(CloseCapture);
    }

    [Test]
    public async Task Enter_with_nothing_typed_just_closes()
    {
        using var context = NewContext();
        var close = context.JSInterop.SetupVoid(CloseCapture);
        close.SetVoidResult();
        var page = context.Render<QuickCapturePage>();

        page.Find("#quick-capture").Input("   ");
        page.Find("form").Submit();

        await Assert.That(await context.Captures.ListInboxAsync()).IsEmpty();
        close.VerifyInvoke(CloseCapture);
    }

    [Test]
    public async Task Text_that_cannot_be_saved_stays_with_the_reason()
    {
        using var context = NewContext();
        context.JSInterop.SetupVoid(CloseCapture).SetVoidResult();
        var page = context.Render<QuickCapturePage>();

        page.Find("#quick-capture").Input(new string('a', Core.Captures.Capture.TextMaxLength + 1));
        page.Find("form").Submit();

        await Assert.That(page.Find("[role=alert]").TextContent).IsEqualTo("A capture can be at most 10,000 characters.");
        await Assert.That(page.Find("#quick-capture").GetAttribute("value")!.Length).IsEqualTo(Core.Captures.Capture.TextMaxLength + 1);
        await Assert.That(context.JSInterop.Invocations.Any(invocation => invocation.Identifier == CloseCapture)).IsFalse();
    }

    [Test]
    public async Task Outside_the_shell_saving_still_works()
    {
        using var context = NewContext();
        context.JSInterop.SetupVoid(CloseCapture).SetException(new JSException("avysen is not defined"));
        var page = context.Render<QuickCapturePage>();

        page.Find("#quick-capture").Input("Buy a birthday card");
        page.Find("form").Submit();

        await Assert.That((await context.Captures.ListInboxAsync()).Single().Text).IsEqualTo("Buy a birthday card");
    }

    [Test]
    public async Task An_open_inbox_shows_a_capture_saved_in_the_capture_window()
    {
        using var context = NewContext();
        context.JSInterop.SetupVoid(CloseCapture).SetVoidResult();
        var inbox = context.Render<InboxPage>();
        var capture = context.Render<QuickCapturePage>();

        capture.Find("#quick-capture").Input("Buy a birthday card");
        capture.Find("form").Submit();

        inbox.WaitForAssertion(() => inbox.Find(".capture-text").MarkupMatches("<p class=\"capture-text\">Buy a birthday card</p>"));
        await Assert.That(inbox.FindAll(".capture-list li").Count).IsEqualTo(1);
    }

    /// <summary>A context where the shell's readiness call succeeds, as in the capture window.</summary>
    [Test]
    public async Task A_second_enter_while_saving_saves_once()
    {
        using var context = NewContext();
        var close = context.JSInterop.SetupVoid(CloseCapture);
        close.SetVoidResult();
        var hold = new TaskCompletionSource();
        context.CaptureStore.HoldAdds = hold;
        var page = context.Render<QuickCapturePage>();

        page.Find("#quick-capture").Input("Buy stamps");
        page.Find("form").Submit();
        page.Find("form").Submit();
        await page.InvokeAsync(hold.SetResult);

        page.WaitForAssertion(() => close.VerifyInvoke(CloseCapture));
        await Assert.That((await context.Captures.ListInboxAsync()).Select(capture => capture.Text)).IsEquivalentTo(["Buy stamps"]);
        await Assert.That(page.Find("#quick-capture").GetAttribute("value")).IsEqualTo("");
    }

    [Test]
    public async Task Text_typed_after_reopening_during_a_save_is_kept()
    {
        using var context = NewContext();
        var close = context.JSInterop.SetupVoid(CloseCapture);
        close.SetVoidResult();
        var hold = new TaskCompletionSource();
        context.CaptureStore.HoldAdds = hold;
        var page = context.Render<QuickCapturePage>();

        page.Find("#quick-capture").Input("Buy stamps");
        page.Find("form").Submit();
        page.Find("#quick-capture").Input("Post the parcel");
        await page.InvokeAsync(hold.SetResult);

        page.WaitForState(() => context.Captures.ListInboxAsync().GetAwaiter().GetResult().Count == 1);
        await Assert.That((await context.Captures.ListInboxAsync()).Select(capture => capture.Text)).IsEquivalentTo(["Buy stamps"]);
        await Assert.That(page.Find("#quick-capture").GetAttribute("value")).IsEqualTo("Post the parcel");
        await Assert.That(close.Invocations).IsEmpty();
    }

    private static AppTestContext NewContext()
    {
        var context = new AppTestContext();
        context.JSInterop.SetupVoid(CaptureReady).SetVoidResult();
        return context;
    }
}
