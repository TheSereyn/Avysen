using Avysen.Host.Logging;

namespace Avysen.Host.Tests.Logging;

/// <summary>The real host writing its log files into its data directory.</summary>
public class HostLoggingTests
{
    [Test]
    public async Task Writes_log_files_in_the_logs_folder_of_the_data_directory()
    {
        string logs;
        await using (var host = await RunningHost.StartAsync())
        {
            await host.StopAsync();
            logs = ReadLogs(host.DataDirectory);
        }

        await Assert.That(logs).Contains("INFO Microsoft.Hosting.Lifetime[0] Application started.");
        await Assert.That(logs).Contains("Application is shutting down...");
    }

    [Test]
    public async Task Never_writes_the_launch_secret_or_session()
    {
        string logs;
        string secret;
        await using (var host = await RunningHost.StartAsync(
            "--Logging:LogLevel:Default=Trace",
            "--Logging:LogLevel:Microsoft.AspNetCore=Trace"))
        {
            secret = host.LaunchSecret;
            using var client = await host.SignInAsync();
            using var page = await client.GetAsync("/today");
            await host.StopAsync();
            logs = ReadLogs(host.DataDirectory);
        }

        // Trace logging of the whole request pipeline still leaves the secret out.
        await Assert.That(logs).Contains("TRCE");
        await Assert.That(logs).DoesNotContain(secret);
        await Assert.That(logs).DoesNotContain("secret=");
    }

    [Test]
    public async Task Takes_its_level_from_configuration()
    {
        string logs;
        await using (var host = await RunningHost.StartAsync("--Logging:LogLevel:Default=Warning"))
        {
            await host.StopAsync();
            logs = ReadLogs(host.DataDirectory);
        }

        await Assert.That(logs).DoesNotContain("Application started.");
    }

    private static string ReadLogs(string dataDirectory)
    {
        var folder = Path.Combine(dataDirectory, FileLoggerProvider.FolderName);
        if (!Directory.Exists(folder))
        {
            return "";
        }

        return string.Concat(Directory.EnumerateFiles(folder, "avysen-*.log").Order().Select(path =>
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }));
    }
}
