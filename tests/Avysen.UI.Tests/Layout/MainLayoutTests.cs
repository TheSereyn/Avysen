using Avysen.UI.Layout;
using Avysen.UI.Tasks.Views;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Avysen.UI.Tests.Layout;

public class MainLayoutTests
{
    private static readonly KeyboardEventArgs _ctrlSlash = new() { Key = "/", Code = "Slash", CtrlKey = true };

    [Test]
    public async Task Renders_the_page_body_inside_the_layout()
    {
        using var context = new AppTestContext();
        RenderFragment body = builder => builder.AddMarkupContent(0, """<p class="body-marker">Body</p>""");

        var layout = context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, body));

        await Assert.That(layout.Find(".app-name").TextContent).IsEqualTo("Avysen");
        await Assert.That(layout.Find("main .body-marker").TextContent).IsEqualTo("Body");
    }

    [Test]
    public async Task Has_main_navigation_with_the_task_views_and_areas()
    {
        using var context = new AppTestContext();

        var layout = context.Render<MainLayout>();

        var nav = layout.Find("nav");
        await Assert.That(nav.GetAttribute("aria-label")).IsEqualTo("Main");
        await Assert.That(nav.QuerySelectorAll("a").Select(link => link.TextContent.Trim())).IsEquivalentTo(["Inbox", "Today", "Upcoming", "Overdue", "Waiting", "All tasks", "Pages", "Areas", "Settings"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Ctrl_slash_opens_the_keyboard_shortcuts_and_lists_every_shortcut()
    {
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>();
        await Assert.That(layout.FindAll("[role=dialog]")).IsEmpty();

        layout.Find(".app").KeyDown(_ctrlSlash);

        var dialog = layout.Find("[role=dialog]");
        await Assert.That(dialog.GetAttribute("aria-modal")).IsEqualTo("true");
        await Assert.That(layout.Find("#" + dialog.GetAttribute("aria-labelledby")).TextContent).IsEqualTo("Keyboard shortcuts");
        var actions = dialog.QuerySelectorAll("tbody tr td:last-child").Select(cell => cell.TextContent).ToList();
        await Assert.That(actions).IsEquivalentTo([.. KeyboardShortcuts.All.Select(shortcut => shortcut.Action), "Quick capture, from anywhere"]);
        var captureKeys = dialog.QuerySelectorAll("tbody tr").Last().QuerySelectorAll("kbd").Select(key => key.TextContent);
        await Assert.That(captureKeys).IsEquivalentTo(["Ctrl", "Alt", "Space"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        context.JSInterop.VerifyFocusAsyncInvoke();
    }

    [Test]
    public async Task A_slash_typed_with_shift_still_counts()
    {
        // On some keyboard layouts the slash is Shift+7, so the key is "/" but the code is not Slash.
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>();

        layout.Find(".app").KeyDown(new KeyboardEventArgs { Key = "/", Code = "Digit7", CtrlKey = true, ShiftKey = true });

        await Assert.That(layout.FindAll("[role=dialog]")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task A_slash_without_ctrl_does_nothing()
    {
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>();

        layout.Find(".app").KeyDown(new KeyboardEventArgs { Key = "/", Code = "Slash" });

        await Assert.That(layout.FindAll("[role=dialog]")).IsEmpty();
    }

    [Test]
    [Arguments("Escape")]
    [Arguments("Ctrl+/")]
    [Arguments("Close")]
    public async Task The_keyboard_shortcuts_close(string how)
    {
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>();
        layout.Find(".app").KeyDown(_ctrlSlash);

        switch (how)
        {
            case "Escape":
                layout.Find("[role=dialog]").KeyDown(new KeyboardEventArgs { Key = "Escape", Code = "Escape" });
                break;
            case "Ctrl+/":
                layout.Find("[role=dialog]").KeyDown(_ctrlSlash);
                break;
            default:
                layout.FindAll("[role=dialog] button").Single(button => button.TextContent.Trim() == "Close").Click();
                break;
        }

        await Assert.That(layout.FindAll("[role=dialog]")).IsEmpty();
    }

    [Test]
    public async Task Nothing_behind_an_open_dialog_can_be_reached()
    {
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>();
        await Assert.That(layout.FindAll("[inert]")).IsEmpty();

        layout.Find(".app").KeyDown(_ctrlSlash);

        await Assert.That(layout.FindAll("[inert] nav, [inert] main, [inert] .shortcuts-button")).Count().IsEqualTo(3);
        await Assert.That(layout.FindAll("[inert] [role=dialog]")).IsEmpty();

        layout.Find(".app").KeyDown(new KeyboardEventArgs { Key = "Escape", Code = "Escape" });

        await Assert.That(layout.FindAll("[inert]")).IsEmpty();
    }

    [Test]
    public async Task The_sidebar_button_opens_the_keyboard_shortcuts_and_names_its_shortcut()
    {
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>();
        var button = layout.Find(".shortcuts-button");

        await Assert.That(button.GetAttribute("aria-keyshortcuts")).IsEqualTo("Control+/");
        button.Click();

        await Assert.That(layout.FindAll("[role=dialog]")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task New_task_opens_the_dialog_and_takes_focus_back_when_it_closes()
    {
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>();
        var button = layout.Find(".new-task");
        await Assert.That(button.TextContent.Trim()).IsEqualTo("New task");
        await Assert.That(button.GetAttribute("aria-keyshortcuts")).IsEqualTo("Control+N");

        button.Click();

        var dialog = layout.Find("[role=dialog]");
        await Assert.That(layout.Find("#" + dialog.GetAttribute("aria-labelledby")).TextContent).IsEqualTo("New task");
        dialog.KeyDown(new KeyboardEventArgs { Key = "Escape", Code = "Escape" });
        await Assert.That(layout.FindAll("[role=dialog]")).IsEmpty();
        // Once for the dialog's field, once for the button.
        context.JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2);
    }

    [Test]
    public async Task The_current_page_is_marked()
    {
        using var context = new AppTestContext();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("today");

        var layout = context.Render<MainLayout>();

        await Assert.That(layout.FindAll("[aria-current=page]").Select(link => link.TextContent)).IsEquivalentTo(["Today"]);
    }

    [Test]
    public async Task The_app_opens_on_Today()
    {
        using var context = new AppTestContext();

        context.Render<StartPage>();

        await Assert.That(new Uri(context.CurrentUri).AbsolutePath).IsEqualTo("/today");
    }

    [Test]
    public async Task Every_control_has_an_accessible_name()
    {
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>();
        layout.Find(".app").KeyDown(_ctrlSlash);

        foreach (var control in layout.FindAll("button, a"))
        {
            var name = control.GetAttribute("aria-label") ?? control.TextContent;
            await Assert.That(name.Trim()).IsNotEmpty().Because($"<{control.LocalName} class=\"{control.ClassName}\"> needs a name");
        }
    }

    [Test]
    public async Task Has_the_error_banner_blazor_shows_on_failure()
    {
        using var context = new AppTestContext();

        var layout = context.Render<MainLayout>();

        await Assert.That(layout.FindAll("#blazor-error-ui")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Reconnect_modal_has_the_elements_its_script_uses()
    {
        using var context = new AppTestContext();

        var modal = context.Render<ReconnectModal>();

        await Assert.That(modal.FindAll("dialog#components-reconnect-modal")).Count().IsEqualTo(1);
        await Assert.That(modal.FindAll("#components-reconnect-button")).Count().IsEqualTo(1);
        await Assert.That(modal.FindAll("#components-resume-button")).Count().IsEqualTo(1);
    }
}
