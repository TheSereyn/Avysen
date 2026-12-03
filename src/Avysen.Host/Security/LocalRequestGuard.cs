using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;

namespace Avysen.Host.Security;

/// <summary>
/// Admits only requests from the app's own window: the Host and Origin headers must name the
/// loopback address and port, and every request needs the session cookie. Also handles the
/// one-time exchange of the launch secret for that cookie.
/// </summary>
public sealed partial class LocalRequestGuard(
    RequestDelegate next,
    SessionGate gate,
    IServer server,
    IWebHostEnvironment environment,
    ILogger<LocalRequestGuard> logger)
{
    public const string CookieName = "Avysen.Session";
    public const string LaunchPath = "/launch";
    public const string DevelopmentSignInPath = "/dev/sign-in";

    private const string ContentSecurityPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; " +
        "connect-src 'self'; manifest-src 'self'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

    private string[]? _allowedHosts;

    public async Task InvokeAsync(HttpContext context)
    {
        AddSecurityHeaders(context.Response);

        if (!IsAllowedHost(context.Request.Host.Value) || !IsAllowedOrigin(context.Request.Headers.Origin))
        {
            LogRefused("host or origin");
            Refuse(context);
            return;
        }

        if (context.Request.Path.Equals(LaunchPath, StringComparison.Ordinal))
        {
            ExchangeLaunchSecret(context);
            return;
        }

        if (DevelopmentSignInEnabled && context.Request.Path.Equals(DevelopmentSignInPath, StringComparison.Ordinal))
        {
            IssueSessionCookie(context, gate.SessionToken);
            context.Response.Redirect("/");
            return;
        }

        if (!gate.IsSessionToken(context.Request.Cookies[CookieName]))
        {
            if (DevelopmentSignInEnabled && HttpMethods.IsGet(context.Request.Method))
            {
                context.Response.Redirect(DevelopmentSignInPath);
                return;
            }

            LogRefused("session cookie");
            Refuse(context);
            return;
        }

        await next(context);
    }

    // The development sign-in is compiled only into Debug builds, and works only in Development.
#if DEBUG
    private bool DevelopmentSignInEnabled => environment.IsDevelopment();
#else
    private static bool DevelopmentSignInEnabled => false;
#endif

    private void ExchangeLaunchSecret(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";

        if (!HttpMethods.IsGet(context.Request.Method)
            || !gate.TryExchange(context.Request.Query["secret"], out var sessionToken))
        {
            LogRefused("launch secret");
            Refuse(context);
            return;
        }

        IssueSessionCookie(context, sessionToken);
        context.Response.Redirect("/");
    }

    private static void IssueSessionCookie(HttpContext context, string sessionToken) =>
        context.Response.Cookies.Append(CookieName, sessionToken, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            IsEssential = true,
        });

    private static void Refuse(HttpContext context) =>
        context.Response.StatusCode = StatusCodes.Status403Forbidden;

    private static void AddSecurityHeaders(HttpResponse response)
    {
        response.Headers.ContentSecurityPolicy = ContentSecurityPolicy;
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers["Referrer-Policy"] = "no-referrer";
    }

    private bool IsAllowedHost(string? host) =>
        host is not null && AllowedHosts().Contains(host, StringComparer.OrdinalIgnoreCase);

    private bool IsAllowedOrigin(string? origin) =>
        string.IsNullOrEmpty(origin)
        || AllowedHosts().Any(host => string.Equals(origin, "http://" + host, StringComparison.OrdinalIgnoreCase));

    private string[] AllowedHosts()
    {
        if (_allowedHosts is not null)
        {
            return _allowedHosts;
        }

        var address = server.Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single();
        var port = new Uri(address).Port;

        // A browser on the developer's machine reaches the Dev Container's forwarded port as localhost.
        _allowedHosts = environment.IsDevelopment()
            ? [$"127.0.0.1:{port}", $"localhost:{port}"]
            : [$"127.0.0.1:{port}"];
        return _allowedHosts;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refused a request: {Check} check failed.")]
    private partial void LogRefused(string check);
}
