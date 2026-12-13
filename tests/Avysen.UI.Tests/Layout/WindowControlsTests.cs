using Avysen.UI.Layout;
using Bunit;

namespace Avysen.UI.Tests.Layout;

public class WindowControlsTests
{
    private const string Module = "./_content/Avysen.UI/Layout/WindowControls.razor.js";

    private static BunitContext ContextWith(WindowControls.WindowState? state)
    {
        var context = new BunitContext();
        var module = context.JSInterop.SetupModule(Module);
        module.Setup<WindowControls.WindowState?>("start", _ => true).SetResult(state);
        module.SetupVoid("stop", _ => true).SetVoidResult();
        context.Renderer.SetRendererInfo(new Microsoft.AspNetCore.Components.RendererInfo("Server", isInteractive: true));
        return context;
    }

    [Test]
    public async Task Draws_nothing_where_there_is_no_window_to_control()
    {
        using var context = ContextWith(null);

        var controls = context.Render<WindowControls>();

        await Assert.That(controls.Markup.Trim()).IsEmpty();
    }

    [Test]
    public async Task Offers_minimise_maximise_and_close_by_name()
    {
        using var context = ContextWith(new(Maximized: false, Focused: true));

        var controls = context.Render<WindowControls>();

        var names = controls.FindAll(".window-controls button").Select(button => button.GetAttribute("aria-label")!);
        await Assert.That(names).IsEquivalentTo(["Minimise", "Maximise", "Close"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(controls.FindAll(".window-controls button").All(button => button.GetAttribute("title") == button.GetAttribute("aria-label"))).IsTrue();
        await Assert.That(controls.Find(".window-controls").GetAttribute("aria-label")).IsEqualTo("Window");
    }

    [Test]
    public async Task Shows_restore_in_place_of_maximise_while_the_window_is_maximised()
    {
        using var context = ContextWith(new(Maximized: true, Focused: true));

        var controls = context.Render<WindowControls>();

        await Assert.That(controls.Find(".window-maximise").GetAttribute("aria-label")).IsEqualTo("Restore");
        await Assert.That(controls.Find(".window-controls").GetAttribute("data-maximized")).IsEqualTo("true");
    }

    [Test]
    public async Task Follows_the_state_the_shell_sends()
    {
        using var context = ContextWith(new(Maximized: false, Focused: true));
        var controls = context.Render<WindowControls>();

        await controls.InvokeAsync(() => controls.Instance.OnWindowState(maximized: true, focused: false));

        await Assert.That(controls.Find(".window-maximise").GetAttribute("aria-label")).IsEqualTo("Restore");
        await Assert.That(controls.Find(".window-controls").GetAttribute("data-focused")).IsEqualTo("false");

        await controls.InvokeAsync(() => controls.Instance.OnWindowState(maximized: false, focused: false));

        await Assert.That(controls.Find(".window-maximise").GetAttribute("aria-label")).IsEqualTo("Maximise");
    }

    [Test]
    public async Task Each_button_asks_the_shell_to_act()
    {
        using var context = ContextWith(new(Maximized: false, Focused: true));
        var minimise = context.JSInterop.SetupVoid("avysen.minimizeWindow").SetVoidResult();
        var toggle = context.JSInterop.SetupVoid("avysen.toggleMaximizeWindow").SetVoidResult();
        var close = context.JSInterop.SetupVoid("avysen.closeWindow").SetVoidResult();
        var controls = context.Render<WindowControls>();

        controls.Find(".window-minimise").Click();
        controls.Find(".window-maximise").Click();
        controls.Find(".window-close").Click();

        await Assert.That(minimise.Invocations.Count).IsEqualTo(1);
        await Assert.That(toggle.Invocations.Count).IsEqualTo(1);
        await Assert.That(close.Invocations.Count).IsEqualTo(1);
    }

    [Test]
    public async Task The_strip_has_a_region_that_moves_the_window_beside_the_buttons()
    {
        using var context = ContextWith(new(Maximized: false, Focused: true));

        var controls = context.Render<WindowControls>();

        await Assert.That(controls.Find(".window-strip > .drag-region")).IsNotNull();
        await Assert.That(controls.FindAll(".drag-region button")).IsEmpty();
        await Assert.That(controls.FindAll(".window-controls .drag-region")).IsEmpty();
    }
}
