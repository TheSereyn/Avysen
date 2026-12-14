using Avysen.UI.Toasts;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Avysen.UI.Tests.Toasts;

public class ToasterTests
{
    [Test]
    public async Task Focus_is_put_back_when_a_toast_goes_whether_it_was_dismissed_or_used()
    {
        using var context = new AppTestContext();
        var toasts = context.Services.GetRequiredService<ToastService>();
        var toaster = context.Render<Toaster>();
        await Assert.That(context.ToasterModule.Invocations["watch"]).Count().IsEqualTo(1);

        await toaster.InvokeAsync(() => toasts.Show("“Garden” archived", "Undo", () => Task.CompletedTask));
        await Assert.That(Calls(context.ToasterModule, "restoreFocus")).IsEqualTo(0);
        await toaster.InvokeAsync(() => toaster.Find(".toast-action").Click());

        await Assert.That(toaster.FindAll(".toast")).IsEmpty();
        await Assert.That(context.ToasterModule.Invocations["restoreFocus"]).Count().IsEqualTo(1);

        await toaster.InvokeAsync(() => toasts.Show("Moved"));
        await toaster.InvokeAsync(() => toaster.Find(".toast-dismiss").Click());

        await Assert.That(context.ToasterModule.Invocations["restoreFocus"]).Count().IsEqualTo(2);
    }

    [Test]
    public async Task Focus_is_left_alone_while_a_toast_is_replaced_by_another()
    {
        using var context = new AppTestContext();
        var toasts = context.Services.GetRequiredService<ToastService>();
        var toaster = context.Render<Toaster>();

        await toaster.InvokeAsync(() => toasts.Show("First"));
        await toaster.InvokeAsync(() => toasts.Show("Second"));

        await Assert.That(Calls(context.ToasterModule, "restoreFocus")).IsEqualTo(0);
    }

    private static int Calls(BunitJSModuleInterop module, string identifier) =>
        module.Invocations.ToArray().Count(call => call.Identifier == identifier);
}
