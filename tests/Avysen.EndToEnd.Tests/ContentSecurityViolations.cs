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
    /// The violations reported since the current document loaded, except those of every VirtualList, such as the page tree
    /// in the margin: Blazor gives its spacers a style attribute, which the policy blocks and reports, and VirtualList then
    /// sets the same height by script. Anything else is a real violation.
    /// </summary>
    public async Task<IReadOnlyList<string>> ListAsync()
    {
        // The event is dispatched as a task, so let any that are queued arrive first.
        await _page.EvaluateAsync("() => new Promise((resolve) => setTimeout(resolve, 50))");
        var violations = await _page.EvaluateAsync<string[]>("() => window.__cspViolations");
        return [.. violations.Where(violation => !(violation.StartsWith("style-src-attr inline ", StringComparison.Ordinal) && violation.Contains("/_framework/blazor.web.", StringComparison.Ordinal)))];
    }
}
