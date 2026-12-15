using System.Security.Cryptography;
using Avysen.Host;
using Avysen.Host.Backups;
using Avysen.UI.Layout;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>
/// The host running in this process with a data directory of its own, and a browser page signed in
/// to it as the app's window is. The test pages in this assembly are added to the app, so they are
/// reachable only here. The host runs in the Development environment, which serves the static web
/// assets from the build rather than a published folder.
/// </summary>
internal sealed class BrowserHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly string _dataDirectory;
    private readonly IBrowserContext _context;
    private readonly IBrowser? _ownBrowser;
    private bool _stopped;

    private BrowserHost(WebApplication app, string dataDirectory, IBrowserContext context, IPage page, ContentSecurityViolations violations, CapturedLogs logs, IBrowser? ownBrowser)
    {
        _ownBrowser = ownBrowser;
        Logs = logs;
        _app = app;
        _dataDirectory = dataDirectory;
        _context = context;
        Page = page;
        Violations = violations;
    }

    public IPage Page { get; }

    public IBrowserContext Context => _context;

    /// <summary>The task a test is about, for tests that have one.</summary>
    public Guid TaskId { get; set; }

    /// <summary>Every Content Security Policy violation the page has reported.</summary>
    public ContentSecurityViolations Violations { get; }

    public IServiceProvider Services => _app.Services;

    /// <summary>The host's data directory, made for this test.</summary>
    public string DataDirectory => _dataDirectory;

    /// <summary>Everything the host has logged, at every level.</summary>
    public CapturedLogs Logs { get; }

    /// <summary>Starts the host and a window on it. Text larger than the usual is a multiple of the default text size.</summary>
    public static async Task<BrowserHost> StartAsync(double textSize = 1)
    {
        var dataDirectory = Path.Combine(Path.GetTempPath(), "avysen-e2e", Guid.NewGuid().ToString("N"));
        var launchSecret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var logs = new CapturedLogs();
        var app = AvysenHost.Create(
            [
                "--environment=Development",
                $"--{AvysenHost.LaunchSecretKey}={launchSecret}",
                $"--Avysen:DataDirectory={dataDirectory}",
            ],
            builder =>
            {
                builder.Logging.AddProvider(logs);
                // Everything, whatever the configuration filters out of the app's own logs.
                builder.Logging.AddFilter<CapturedLogs>(null, LogLevel.Trace);
                builder.Services.AddSingleton(new RouteAssemblies([typeof(BrowserHost).Assembly]));
                builder.Services.AddScoped<TestPages.MountedEmbeds>();

                // No workflow here is about backups, and a new data folder's daily backup is due at once: every host would
                // write and check one as its test runs, and could still be writing it when the test removes the folder.
                // The Host tests cover backups.
                builder.Services.Remove(builder.Services.Single(service => service.ServiceType == typeof(IHostedService) && service.ImplementationType == typeof(BackupScheduler)));
                builder.Services.Configure<CircuitOptions>(options =>
                    options.RootComponents.RegisterForJavaScript<TestPages.TestTaskEmbed>(TestPages.TestTaskEmbed.Identifier));
            });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single();

        var ownBrowser = textSize == 1 ? null : await Browser.LaunchWithTextSizeAsync(textSize);
        var context = await (ownBrowser ?? Browser.Current).NewContextAsync(new BrowserNewContextOptions { BaseURL = address });
        var page = await context.NewPageAsync();
        var violations = await ContentSecurityViolations.WatchAsync(page);
        await page.GotoAsync($"/launch?secret={launchSecret}");
        return new BrowserHost(app, dataDirectory, context, page, violations, logs, ownBrowser);
    }

    /// <summary>Goes to a page and waits until Blazor has made it interactive.</summary>
    public async Task OpenAsync(string path)
    {
        await Page.GotoAsync(path);
        await Page.WaitForFunctionAsync("() => document.querySelector('[data-interactive]') !== null");
    }

    /// <summary>
    /// Closes the window and stops the app, leaving its data directory in place. Stopping waits for the saves that
    /// screens have put off for a moment, since the server keeps a closed window's screen until it times out and a save
    /// that ran after the stop would open the database again.
    /// </summary>
    public async Task StopAsync()
    {
        if (!_stopped)
        {
            _stopped = true;
            await _context.DisposeAsync();
            await _app.StopAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        if (_ownBrowser is not null)
        {
            await _ownBrowser.DisposeAsync();
        }

        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();

        // On Windows a file that was open a moment ago can stay locked for a moment. Anything still holding it after
        // this long is a real leak, and the last attempt's exception is thrown.
        for (var attempt = 1; Directory.Exists(_dataDirectory); attempt++)
        {
            try
            {
                Directory.Delete(_dataDirectory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 20)
            {
                await Task.Delay(100);
            }
        }
    }
}
