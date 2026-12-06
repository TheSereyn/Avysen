using System.Net;
using System.Text.RegularExpressions;

namespace Avysen.Host.Tests;

public partial class BlazorPageTests
{
    [Test]
    public async Task Serves_pages_for_interactive_server_rendering()
    {
        await using var host = await RunningHost.StartAsync();

        var client = await host.SignInAsync();
        var html = await client.GetStringAsync("/today");

        await Assert.That(html).Contains("<title>Today · Avysen</title>");
        await Assert.That(html).Matches(HeadingPattern());
        await Assert.That(html).Contains("""<!--Blazor:{"type":"server""");
        await Assert.That(html).Contains("""id="components-reconnect-modal""");
    }

    [Test]
    public async Task Opens_on_Today()
    {
        await using var host = await RunningHost.StartAsync();
        var client = await host.SignInAsync();

        using var response = await client.GetAsync("/");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
        await Assert.That(new Uri(client.BaseAddress!, response.Headers.Location!).AbsolutePath).IsEqualTo("/today");
    }

    [Test]
    public async Task Serves_every_script_and_stylesheet_the_page_links()
    {
        await using var host = await RunningHost.StartAsync();
        var client = await host.SignInAsync();
        var html = await client.GetStringAsync("/today");

        var assets = AssetPattern().Matches(html).Select(match => match.Groups["url"].Value).ToList();

        await Assert.That(assets).Contains(url => url.StartsWith("_framework/blazor.web.", StringComparison.Ordinal));
        await Assert.That(assets).Contains(url => url.EndsWith(".css", StringComparison.Ordinal));
        foreach (var asset in assets)
        {
            using var response = await client.GetAsync(asset);
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK).Because(asset);
        }
    }

    [Test]
    public async Task Accepts_interactive_server_connections()
    {
        await using var host = await RunningHost.StartAsync();
        var client = await host.SignInAsync();

        using var response = await client.PostAsync("_blazor/negotiate?negotiateVersion=1", content: null);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Shows_the_not_found_page_for_an_unknown_address()
    {
        await using var host = await RunningHost.StartAsync();
        var client = await host.SignInAsync();

        using var response = await client.GetAsync("no-such-page");
        var html = await response.Content.ReadAsStringAsync();

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(html).Contains("Not found");
    }

    [GeneratedRegex("""<h1[^>]*>Today</h1>""")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"(?:src|href)=""(?<url>(?:_framework|_content)/[^""]+)""")]
    private static partial Regex AssetPattern();
}
