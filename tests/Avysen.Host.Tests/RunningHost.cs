using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using HostDataDirectory = Avysen.Host.Storage.DataDirectory;

namespace Avysen.Host.Tests;

/// <summary>The real host, started on Kestrel for one test with a fresh launch secret and its own temporary data directory.</summary>
internal sealed class RunningHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly List<HttpClient> _clients = [];
    private bool _stopped;
    private bool _ownsDataDirectory = true;

    private RunningHost(WebApplication app, Uri address, string launchSecret, string dataDirectory)
    {
        _app = app;
        Address = address;
        LaunchSecret = launchSecret;
        DataDirectory = dataDirectory;
    }

    public Uri Address { get; }

    public string LaunchSecret { get; }

    public string DataDirectory { get; }

    /// <summary>The host's services, to set up what a test needs through the app's own services.</summary>
    public IServiceProvider Services => _app.Services;

    public static Task<RunningHost> StartAsync(params string[] args) => StartAsync(NewDataDirectory(), args);

    /// <summary>Starts the host on a data directory the test owns, which is left in place after disposal.</summary>
    public static async Task<RunningHost> StartInAsync(string dataDirectory, params string[] args)
    {
        var host = await StartAsync(dataDirectory, args);
        host._ownsDataDirectory = false;
        return host;
    }

    private static async Task<RunningHost> StartAsync(string dataDirectory, string[] args)
    {
        var launchSecret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var app = AvysenHost.Create(
        [
            .. args,
            $"--{AvysenHost.LaunchSecretKey}={launchSecret}",
            $"--{HostDataDirectory.ConfigurationKey}={dataDirectory}",
        ]);
        await app.StartAsync();

        var address = app.Services.GetRequiredService<IServer>()
            .Features.GetRequiredFeature<IServerAddressesFeature>()
            .Addresses.Single();

        return new RunningHost(app, new Uri(address), launchSecret, dataDirectory);
    }

    /// <summary>A client with no session cookie that does not follow redirects.</summary>
    public HttpClient CreateClient()
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new CookieContainer() })
        {
            BaseAddress = Address,
        };
        _clients.Add(client);
        return client;
    }

    /// <summary>A client that has exchanged the launch secret for the session cookie, as the shell's window does.</summary>
    public async Task<HttpClient> SignInAsync()
    {
        var client = CreateClient();
        using var response = await client.GetAsync($"launch?secret={LaunchSecret}");
        if (response.StatusCode != HttpStatusCode.Redirect)
        {
            throw new InvalidOperationException($"Signing in returned {(int)response.StatusCode}.");
        }

        return client;
    }

    public static string NewDataDirectory() =>
        Path.Combine(Path.GetTempPath(), "avysen-tests", Guid.NewGuid().ToString("N"));

    public static void DeleteDataDirectory(string dataDirectory)
    {
        SqliteConnection.ClearAllPools();

        // On Windows a host process that has just exited can still hold the database open for a moment.
        for (var attempt = 1; Directory.Exists(dataDirectory); attempt++)
        {
            try
            {
                Directory.Delete(dataDirectory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 50)
            {
                Thread.Sleep(100);
            }
        }
    }

    /// <summary>Stops the host, leaving its data directory in place until disposal.</summary>
    public async Task StopAsync()
    {
        if (!_stopped)
        {
            _stopped = true;
            await _app.StopAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }

        await StopAsync();
        await _app.DisposeAsync();
        if (_ownsDataDirectory)
        {
            DeleteDataDirectory(DataDirectory);
        }
    }
}
