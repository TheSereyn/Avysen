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
}
