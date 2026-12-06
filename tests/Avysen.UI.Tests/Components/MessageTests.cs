using Avysen.UI.Components;
using Bunit;
using Microsoft.AspNetCore.Components.Web;

namespace Avysen.UI.Tests.Components;

public class MessageTests
{
    [Test]
    public async Task An_error_is_announced_and_a_warning_is_not()
    {
        using var context = new BunitContext();

        var error = context.Render<Message>(parameters => parameters.Add(p => p.Kind, MessageKind.Error).AddChildContent("It wasn't saved."));
        var warning = context.Render<Message>(parameters => parameters.AddChildContent("Complete them too?"));

        await Assert.That(error.Find(".message.error").GetAttribute("role")).IsEqualTo("alert");
        await Assert.That(error.Find(".message").TextContent.Trim()).IsEqualTo("It wasn't saved.");
        await Assert.That(warning.Find(".message.warning").HasAttribute("role")).IsFalse();
    }

    [Test]
    public async Task A_message_can_be_a_named_group_with_actions()
    {
        using var context = new BunitContext();

        var message = context.Render<Message>(parameters => parameters.AddUnmatched("role", "group").AddUnmatched("aria-label", "Complete Paint the shed")
            .Add(p => p.Actions, "<button>Complete all</button>"));

        await Assert.That(message.Find("[role=group]").GetAttribute("aria-label")).IsEqualTo("Complete Paint the shed");
        await Assert.That(message.Find(".message-actions button").TextContent).IsEqualTo("Complete all");
    }

    [Test]
    public async Task An_empty_state_says_what_will_appear_and_can_offer_to_add_it()
    {
        using var context = new BunitContext();

        var empty = context.Render<EmptyState>(parameters => parameters.AddChildContent("New captures land here.").Add(p => p.Action, "<button>Capture</button>"));

        await Assert.That(empty.Find("p").TextContent).IsEqualTo("New captures land here.");
        await Assert.That(empty.FindAll("button")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task A_dialog_is_named_by_its_title_and_takes_focus()
    {
        using var context = new BunitContext();

        var dialog = context.Render<Dialog>(parameters => parameters.Add(p => p.Title, "New task").AddChildContent("<p>Content</p>"));

        var element = dialog.Find("[role=dialog]");
        await Assert.That(element.GetAttribute("aria-modal")).IsEqualTo("true");
        await Assert.That(dialog.Find("#" + element.GetAttribute("aria-labelledby")).TextContent).IsEqualTo("New task");
        context.JSInterop.VerifyFocusAsyncInvoke();
    }

    [Test]
    public async Task A_dialog_can_leave_focus_to_a_field_inside_it()
    {
        using var context = new BunitContext();

        context.Render<Dialog>(parameters => parameters.Add(p => p.Title, "New task").Add(p => p.TakeFocus, false));

        await Assert.That(context.JSInterop.Invocations).IsEmpty();
    }

    [Test]
    public async Task Escape_closes_a_dialog_and_other_keys_do_not()
    {
        using var context = new BunitContext();
        var closed = 0;
        var dialog = context.Render<Dialog>(parameters => parameters.Add(p => p.Title, "New task").Add(p => p.OnClose, () => closed++));

        dialog.Find("[role=dialog]").KeyDown(new KeyboardEventArgs { Key = "a" });
        await Assert.That(closed).IsEqualTo(0);

        dialog.Find("[role=dialog]").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        await Assert.That(closed).IsEqualTo(1);
    }
}
