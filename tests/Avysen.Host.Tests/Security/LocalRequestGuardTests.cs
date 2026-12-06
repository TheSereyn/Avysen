using System.Net;
using System.Text.RegularExpressions;
using Avysen.Host.Security;

namespace Avysen.Host.Tests.Security;

public partial class LocalRequestGuardTests
{
    [Test]
    [Arguments("GET", "/")]
    [Arguments("GET", "/no-such-page")]
    [Arguments("GET", "/_framework/blazor.web.js")]
    [Arguments("POST", "/_blazor/negotiate?negotiateVersion=1")]
    public async Task Refuses_requests_without_the_session_cookie(string method, string path)
    {
        await using var host = await RunningHost.StartAsync();
        var client = host.CreateClient();

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Refuses_a_session_cookie_it_did_not_issue()
    {
        await using var host = await RunningHost.StartAsync();
        var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("Cookie", $"{LocalRequestGuard.CookieName}=forged");

        using var response = await client.SendAsync(request);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Exchanges_the_launch_secret_for_a_strict_http_only_session_cookie()
    {
        await using var host = await RunningHost.StartAsync();
        var client = host.CreateClient();

        using var response = await client.GetAsync($"launch?secret={host.LaunchSecret}");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
        await Assert.That(response.Headers.Location?.OriginalString).IsEqualTo("/");
        await Assert.That(response.Headers.CacheControl?.NoStore).IsTrue();
        var cookie = response.Headers.GetValues("Set-Cookie").Single();
        await Assert.That(cookie).StartsWith($"{LocalRequestGuard.CookieName}=");
        await Assert.That(cookie).Contains("httponly", StringComparison.OrdinalIgnoreCase);
        await Assert.That(cookie).Contains("samesite=strict", StringComparison.OrdinalIgnoreCase);
        await Assert.That(cookie).Contains("path=/", StringComparison.OrdinalIgnoreCase);

        using var page = await client.GetAsync("/today");
        await Assert.That(page.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Refuses_a_launch_secret_that_was_already_used()
    {
        await using var host = await RunningHost.StartAsync();
        await host.SignInAsync();
        var second = host.CreateClient();

        using var response = await second.GetAsync($"launch?secret={host.LaunchSecret}");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(response.Headers.Contains("Set-Cookie")).IsFalse();
    }

    [Test]
    [Arguments("launch")]
    [Arguments("launch?secret=")]
    [Arguments("launch?secret=0123456789abcdef0123456789abcdef")]
    public async Task Refuses_a_missing_or_wrong_launch_secret(string path)
    {
        await using var host = await RunningHost.StartAsync();
        var client = host.CreateClient();

        using var response = await client.GetAsync(path);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(response.Headers.Contains("Set-Cookie")).IsFalse();
    }

    [Test]
    public async Task A_wrong_secret_does_not_use_up_the_real_one()
    {
        await using var host = await RunningHost.StartAsync();
        using var wrong = await host.CreateClient().GetAsync("launch?secret=0123456789abcdef0123456789abcdef");

        await host.SignInAsync();
    }

    [Test]
    [Arguments("evil.example")]
    [Arguments("localhost")]
    [Arguments("127.0.0.1:1")]
    public async Task Refuses_a_foreign_host_header_even_with_the_cookie(string host)
    {
        await using var running = await RunningHost.StartAsync();
        var client = await running.SignInAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Host = host == "localhost" ? $"localhost:{running.Address.Port}" : host;

        using var response = await client.SendAsync(request);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    [Arguments("http://evil.example")]
    [Arguments("null")]
    [Arguments("https://127.0.0.1")]
    public async Task Refuses_a_foreign_origin_even_with_the_cookie(string origin)
    {
        await using var host = await RunningHost.StartAsync();
        var client = await host.SignInAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "_blazor/negotiate?negotiateVersion=1");
        request.Headers.Add("Origin", origin);

        using var response = await client.SendAsync(request);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Accepts_the_apps_own_origin()
    {
        await using var host = await RunningHost.StartAsync();
        var client = await host.SignInAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "_blazor/negotiate?negotiateVersion=1");
        request.Headers.Add("Origin", $"http://127.0.0.1:{host.Address.Port}");

        using var response = await client.SendAsync(request);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Does_not_answer_cross_origin_preflight_requests()
    {
        await using var host = await RunningHost.StartAsync();
        var client = await host.SignInAsync();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/");
        request.Headers.Add("Origin", "http://evil.example");
        request.Headers.Add("Access-Control-Request-Method", "POST");

        using var response = await client.SendAsync(request);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(response.Headers.Contains("Access-Control-Allow-Origin")).IsFalse();
    }

    [Test]
    public async Task Sends_a_strict_content_security_policy()
    {
        await using var host = await RunningHost.StartAsync();
        var client = await host.SignInAsync();

        using var response = await client.GetAsync("/today");
        var policy = response.Headers.GetValues("Content-Security-Policy").Single();

        await Assert.That(policy).Contains("default-src 'none'");
        await Assert.That(policy).Contains("script-src 'self';");
        await Assert.That(policy).Contains("style-src 'self';");
        await Assert.That(policy).Contains("base-uri 'self';");
        await Assert.That(policy).DoesNotContain("unsafe-inline");
        await Assert.That(policy).DoesNotContain("unsafe-eval");
        await Assert.That(response.Headers.GetValues("X-Content-Type-Options").Single()).IsEqualTo("nosniff");
    }

    [Test]
    public async Task Page_has_no_inline_scripts_or_styles()
    {
        await using var host = await RunningHost.StartAsync();
        var client = await host.SignInAsync();

        var html = await client.GetStringAsync("/today");

        await Assert.That(ScriptTag().Matches(html).Count).IsGreaterThan(0);
        await Assert.That(ScriptTag().Matches(html).Where(tag => !tag.Value.Contains(" src=", StringComparison.Ordinal))).IsEmpty();
        await Assert.That(html).DoesNotContain("<style");
        await Assert.That(html).DoesNotContain(" style=");
    }

    [Test]
    public async Task Development_sign_in_is_refused_outside_development()
    {
        await using var host = await RunningHost.StartAsync("--environment", "Production");
        var client = host.CreateClient();

        using var response = await client.GetAsync(LocalRequestGuard.DevelopmentSignInPath);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Development_sign_in_exists_only_in_debug_builds()
    {
        await using var host = await RunningHost.StartAsync("--environment", "Development");
        var client = host.CreateClient();

        using var response = await client.GetAsync(LocalRequestGuard.DevelopmentSignInPath);

#if DEBUG
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
        using var page = await client.GetAsync("/today");
        await Assert.That(page.StatusCode).IsEqualTo(HttpStatusCode.OK);
#else
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
#endif
    }

    [Test]
    public async Task Development_allows_localhost_for_the_forwarded_port()
    {
        await using var host = await RunningHost.StartAsync("--environment", "Development");
        var client = await host.SignInAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/today");
        request.Headers.Host = $"localhost:{host.Address.Port}";

        using var response = await client.SendAsync(request);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [GeneratedRegex("<script[^>]*>")]
    private static partial Regex ScriptTag();
}
