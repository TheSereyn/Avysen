using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>
/// One Chromium for the whole test run. Playwright downloads it on first use, into its own cache
/// outside the repository.
/// </summary>
public static class Browser
{
    private static IPlaywright? _playwright;
    private static IBrowser? _browser;

    public static IBrowser Current => _browser ?? throw new InvalidOperationException("The browser hasn't started.");

    /// <summary>
    /// A browser of its own whose default text size is this many times the usual, as a user who has made text larger has.
    /// Unlike a page that sets the size of its root element, this makes the media queries in ems, which count larger text as
    /// a narrower window, see it too. The caller closes it.
    /// </summary>
    public static async Task<IBrowser> LaunchWithTextSizeAsync(double scale)
    {
        var size = (int)Math.Round(16 * scale);
        return await _playwright!.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Args = [$"--blink-settings=defaultFontSize={size},defaultFixedFontSize={size}"] });
    }

    [Before(TestSession)]
    public static async Task StartAsync()
    {
        var exitCode = Microsoft.Playwright.Program.Main(["install", "chromium", "--only-shell"]);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"Installing Chromium for Playwright failed with exit code {exitCode}.");
        }

        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync();
    }

    [After(TestSession)]
    public static async Task StopAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();
    }
}
