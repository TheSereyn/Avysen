using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>
/// Collects the Content Security Policy violations a page reports, from the start of every document
/// it loads, through the browser's <c>securitypolicyviolation</c> event.
/// </summary>
internal sealed class ContentSecurityViolations
{
    private readonly IPage _page;

    private ContentSecurityViolations(IPage page) => _page = page;

    public static async Task<ContentSecurityViolations> WatchAsync(IPage page)
    {
        // Playwright's init scripts run before the page's own and aren't subject to its policy.
        await page.AddInitScriptAsync("""
            window.__cspViolations = [];
            document.addEventListener('securitypolicyviolation', (event) => {
              window.__cspViolations.push(`${event.effectiveDirective} ${event.blockedURI} ${event.sourceFile}:${event.lineNumber} ${event.sample}`);
            });
            """);
        return new ContentSecurityViolations(page);
    }

    /// <summary>
    /// Every violation reported since the current document loaded, whichever script or markup caused it, since
    /// the policy blocks inline styles wherever they come from.
    /// </summary>
    public async Task<IReadOnlyList<string>> ListAsync()
    {
        // The event is dispatched as a task, so let any that are queued arrive first.
        await _page.EvaluateAsync("() => new Promise((resolve) => setTimeout(resolve, 50))");
        var violations = await _page.EvaluateAsync<string[]>("() => window.__cspViolations");
        return [.. violations];
    }
}
