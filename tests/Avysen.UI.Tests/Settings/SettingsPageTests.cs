using Avysen.Core.Captures;
using Avysen.UI.Settings;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Assertions.Enums;

namespace Avysen.UI.Tests.Settings;

public class SettingsPageTests
{
    [Test]
    public async Task Shows_the_quick_capture_shortcut()
    {
        using var context = new AppTestContext();

        var page = context.Render<SettingsPage>();

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("Settings");
        await Assert.That(Keys(page)).IsEquivalentTo(["Ctrl", "Alt", "Space"], CollectionOrdering.Matching);
        await Assert.That(page.FindAll("section[aria-labelledby=quick-capture-heading] button").Select(button => button.TextContent.Trim())).IsEquivalentTo(["Change shortcut"]);
    }

    [Test]
    public async Task Says_which_version_is_running()
    {
        using var context = new AppTestContext();

        var page = context.Render<SettingsPage>();

        var about = page.FindAll("section[aria-labelledby=about-heading] dd").Select(value => value.TextContent);
        await Assert.That(about).IsEquivalentTo(["1.2.3", ".NET 10.0.0"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Records_a_new_shortcut_from_the_keys_pressed_and_announces_it()
    {
        using var context = new AppTestContext();
        Shortcut? announced = null;
        context.Services.GetRequiredService<CaptureShortcutService>().Changed += shortcut =>
        {
            announced = shortcut;
            return Task.CompletedTask;
        };
        var page = context.Render<SettingsPage>();

        page.FindAll("section[aria-labelledby=quick-capture-heading] button").Single(button => button.TextContent.Trim() == "Change shortcut").Click();
        context.JSInterop.VerifyFocusAsyncInvoke();
        var recorder = page.Find("#shortcut-recorder");
        recorder.KeyDown(new KeyboardEventArgs { Key = "Control", Code = "ControlLeft", CtrlKey = true });
        await Assert.That(page.FindAll("#shortcut-recorder")).Count().IsEqualTo(1);
        page.Find("#shortcut-recorder").KeyDown(new KeyboardEventArgs { Key = "K", Code = "KeyK", CtrlKey = true, ShiftKey = true });

        var expected = new Shortcut(Control: true, Alt: false, Shift: true, Super: false, "K");
        await Assert.That(await context.Services.GetRequiredService<CaptureShortcutService>().GetAsync()).IsEqualTo(expected);
        await Assert.That(announced).IsEqualTo(expected);
        await Assert.That(Keys(page)).IsEquivalentTo(["Ctrl", "Shift", "K"], CollectionOrdering.Matching);
        await Assert.That(page.Find("section[aria-labelledby=quick-capture-heading] [role=status]").TextContent).IsEqualTo("Saved");
        await Assert.That(page.FindAll("#shortcut-recorder")).IsEmpty();
    }

    [Test]
    public async Task Says_when_the_keys_cannot_be_a_shortcut_and_keeps_listening()
    {
        using var context = new AppTestContext();
        var page = context.Render<SettingsPage>();

        page.FindAll("section[aria-labelledby=quick-capture-heading] button").Single(button => button.TextContent.Trim() == "Change shortcut").Click();
        page.Find("#shortcut-recorder").KeyDown(new KeyboardEventArgs { Key = "K", Code = "KeyK", ShiftKey = true });

        await Assert.That(page.Find("section[aria-labelledby=quick-capture-heading] [role=alert]").TextContent).Contains("can't be a shortcut");
        await Assert.That(page.FindAll("#shortcut-recorder")).Count().IsEqualTo(1);
        await Assert.That(await context.Services.GetRequiredService<CaptureShortcutService>().GetAsync()).IsEqualTo(Shortcut.DefaultCapture);
    }

    [Test]
    public async Task Escape_cancels_recording()
    {
        using var context = new AppTestContext();
        var page = context.Render<SettingsPage>();

        page.FindAll("section[aria-labelledby=quick-capture-heading] button").Single(button => button.TextContent.Trim() == "Change shortcut").Click();
        page.Find("#shortcut-recorder").KeyDown(new KeyboardEventArgs { Key = "Escape", Code = "Escape" });

        await Assert.That(page.FindAll("#shortcut-recorder")).IsEmpty();
        await Assert.That(context.SettingsStore.Values).IsEmpty();
    }

    [Test]
    public async Task A_changed_shortcut_can_go_back_to_the_default()
    {
        using var context = new AppTestContext();
        await context.Services.GetRequiredService<CaptureShortcutService>().SetAsync(new Shortcut(Control: false, Alt: false, Shift: false, Super: true, "K"));
        var page = context.Render<SettingsPage>();
        await Assert.That(Keys(page)).IsEquivalentTo(["Super", "K"], CollectionOrdering.Matching);

        page.FindAll("section[aria-labelledby=quick-capture-heading] button").Single(button => button.TextContent.Trim().StartsWith("Use", StringComparison.Ordinal)).Click();

        await Assert.That(Keys(page)).IsEquivalentTo(["Ctrl", "Alt", "Space"], CollectionOrdering.Matching);
        await Assert.That(page.FindAll("section[aria-labelledby=quick-capture-heading] button").Select(button => button.TextContent.Trim())).IsEquivalentTo(["Change shortcut"]);
    }

    [Test]
    [Arguments("KeyA", "A")]
    [Arguments("Digit7", "7")]
    [Arguments("F12", "F12")]
    [Arguments("Space", "Space")]
    public async Task Reads_keys_by_their_position(string code, string key)
    {
        var shortcut = ShortcutInput.FromKeyboard(new KeyboardEventArgs { Code = code, CtrlKey = true, AltKey = true });

        await Assert.That(shortcut).IsEqualTo(new Shortcut(Control: true, Alt: true, Shift: false, Super: false, key));
    }

    [Test]
    [Arguments("ControlLeft")]
    [Arguments("ShiftRight")]
    [Arguments("Enter")]
    [Arguments("Slash")]
    public async Task Modifiers_alone_and_other_keys_give_no_shortcut(string code)
    {
        await Assert.That(ShortcutInput.FromKeyboard(new KeyboardEventArgs { Code = code, CtrlKey = true })).IsNull();
    }

    private static List<string> Keys(IRenderedComponent<SettingsPage> page) =>
        page.FindAll("#capture-shortcut kbd").Select(key => key.TextContent).ToList();
}
