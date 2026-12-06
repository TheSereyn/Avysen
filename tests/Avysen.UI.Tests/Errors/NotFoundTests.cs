using Avysen.UI.Errors;
using Bunit;

namespace Avysen.UI.Tests.Errors;

public class NotFoundTests
{
    [Test]
    public async Task Links_back_to_the_start_page()
    {
        using var context = new BunitContext();

        var page = context.Render<NotFound>();

        await Assert.That(page.Find("h1").TextContent).IsEqualTo("Not found");
        await Assert.That(page.Find("a").GetAttribute("href")).IsEqualTo("/");
    }

    [Test]
    public async Task The_error_bar_has_what_blazors_script_looks_for()
    {
        using var context = new BunitContext();

        var bar = context.Render<ErrorBar>(parameters => parameters.Add(p => p.ReloadHref, "capture"));

        await Assert.That(bar.Find("#blazor-error-ui a.reload").GetAttribute("href")).IsEqualTo("capture");
        await Assert.That(bar.Find("#blazor-error-ui button.dismiss").GetAttribute("aria-label")).IsEqualTo("Dismiss");
    }
}
