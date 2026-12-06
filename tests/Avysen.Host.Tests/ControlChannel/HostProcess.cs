using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Avysen.Host.Tests.ControlChannel;

/// <summary>The built Avysen.Host executable, started as a child process as the shell does.</summary>
internal sealed class HostProcess : IAsyncDisposable
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

    private readonly Process _process;
    private readonly StringBuilder _standardError = new();

    private readonly string _dataDirectory;

    private HostProcess(Process process, string launchSecret, string dataDirectory)
    {
        _process = process;
        LaunchSecret = launchSecret;
        _dataDirectory = dataDirectory;
        _process.ErrorDataReceived += (_, e) =>
        {
            lock (_standardError)
            {
                _standardError.AppendLine(e.Data);
            }
        };
        _process.BeginErrorReadLine();
    }

    /// <summary>The launch secret passed in the environment, as the shell does.</summary>
    public string LaunchSecret { get; }

    public string DataDirectory => _dataDirectory;

    public string StandardError
    {
        get
        {
            lock (_standardError)
            {
                return _standardError.ToString();
            }
        }
    }

    public static HostProcess Start(params string[] args) => Start(new Dictionary<string, string>(), args);

    /// <summary>Starts the host with extra environment variables, which override the ones it would inherit.</summary>
    public static HostProcess Start(IReadOnlyDictionary<string, string> environment, params string[] args)
    {
        var executable = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "Avysen.Host.exe" : "Avysen.Host");
        var startInfo = new ProcessStartInfo(executable)
        {
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        startInfo.Environment.Remove("ASPNETCORE_ENVIRONMENT");
        startInfo.Environment.Remove("DOTNET_ENVIRONMENT");

        var launchSecret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        startInfo.Environment["Avysen__LaunchSecret"] = launchSecret;

        // Never touch the real user data folder.
        var dataDirectory = RunningHost.NewDataDirectory();
        startInfo.Environment["Avysen__DataDirectory"] = dataDirectory;

        foreach (var (name, value) in environment)
        {
            startInfo.Environment[name] = value;
        }

        return new HostProcess(Process.Start(startInfo)!, launchSecret, dataDirectory);
    }

    /// <summary>A client that has exchanged the launch secret for the session cookie.</summary>
    public async Task<HttpClient> SignInAsync(int port)
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new CookieContainer() })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}/"),
        };
        using var response = await client.GetAsync($"launch?secret={LaunchSecret}");
        if (response.StatusCode != HttpStatusCode.Redirect)
        {
            client.Dispose();
            throw new InvalidOperationException($"Signing in returned {(int)response.StatusCode}.");
        }

        return client;
    }

    public async Task<string?> ReadLineAsync() =>
        await _process.StandardOutput.ReadLineAsync().WaitAsync(_timeout);

    /// <summary>Everything written to standard output after the lines already read, up to exit.</summary>
    public async Task<string> ReadRestOfOutputAsync() =>
        await _process.StandardOutput.ReadToEndAsync().WaitAsync(_timeout);

    public async Task SendAsync(string line)
    {
        await _process.StandardInput.WriteAsync(line + "\n");
        await _process.StandardInput.FlushAsync();
    }

    public void CloseInput() => _process.StandardInput.Close();

    public async Task<int> WaitForExitAsync()
    {
        await _process.WaitForExitAsync().WaitAsync(_timeout);
        return _process.ExitCode;
    }

    public async Task WaitForStandardErrorAsync(string text)
    {
        var deadline = DateTime.UtcNow + _timeout;
        while (!StandardError.Contains(text, StringComparison.Ordinal))
        {
            if (DateTime.UtcNow > deadline || _process.HasExited)
            {
                throw new TimeoutException($"The host did not write \"{text}\" to standard error.");
            }

            await Task.Delay(50);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync();
        }

        _process.Dispose();
        RunningHost.DeleteDataDirectory(_dataDirectory);
    }
}
