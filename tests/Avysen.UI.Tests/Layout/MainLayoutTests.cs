using Avysen.UI.Layout;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace Avysen.UI.Tests.Layout;

public class MainLayoutTests
{
    [Test]
    public async Task Renders_the_page_body_inside_the_layout()
    {
        using var context = new BunitContext();
        RenderFragment body = builder => builder.AddMarkupContent(0, """<p class="body-marker">Body</p>""");

        var layout = context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, body));

        await Assert.That(layout.Find(".app-name").TextContent).IsEqualTo("Avysen");
        await Assert.That(layout.Find("main .body-marker").TextContent).IsEqualTo("Body");
    }

    [Test]
    public async Task Has_the_error_banner_blazor_shows_on_failure()
    {
        using var context = new BunitContext();

        var layout = context.Render<MainLayout>();

        await Assert.That(layout.FindAll("#blazor-error-ui")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Reconnect_modal_has_the_elements_its_script_uses()
    {
        using var context = new BunitContext();

        var modal = context.Render<ReconnectModal>();

        await Assert.That(modal.FindAll("dialog#components-reconnect-modal")).Count().IsEqualTo(1);
        await Assert.That(modal.FindAll("#components-reconnect-button")).Count().IsEqualTo(1);
        await Assert.That(modal.FindAll("#components-resume-button")).Count().IsEqualTo(1);
    }
}
