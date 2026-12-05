using Avysen.Data.Database;
using Avysen.Host.Tests.ControlChannel;
using Microsoft.Data.Sqlite;
using HostDataDirectory = Avysen.Host.Storage.DataDirectory;

namespace Avysen.Host.Tests;

/// <summary>The host process exits with code 1, and says why, whatever stops it from starting.</summary>
public class StartupFailureTests
{
    [Test]
    public async Task Exits_with_code_1_when_the_data_directory_cannot_be_created()
    {
        var parent = RunningHost.NewDataDirectory();
        try
        {
            // A file where a folder of the data directory's path should be.
            Directory.CreateDirectory(parent);
            var blocking = Path.Combine(parent, "not-a-folder");
            await File.WriteAllTextAsync(blocking, "");

            await using var host = HostProcess.Start($"--{HostDataDirectory.ConfigurationKey}={Path.Combine(blocking, "avysen")}");

            await Assert.That(await host.WaitForExitAsync()).IsEqualTo(1);
            await Assert.That(host.StandardError).Contains("Hosting failed to start");
            // The cause names the file in the way (Windows names it alone, Linux the full path below it).
            await Assert.That(host.StandardError).Contains(blocking);
            await Assert.That(host.StandardError).DoesNotContain("Unhandled exception");
        }
        finally
        {
            RunningHost.DeleteDataDirectory(parent);
        }
    }

    [Test]
    public async Task Exits_with_code_1_when_the_host_cannot_be_configured()
    {
        // The command line overrides the valid secret HostProcess passes in the environment.
        await using var host = HostProcess.Start($"--{AvysenHost.LaunchSecretKey}=too-short");

        await Assert.That(await host.WaitForExitAsync()).IsEqualTo(1);
        await Assert.That(host.StandardError).Contains("The host could not start");
        await Assert.That(host.StandardError).Contains("The launch secret must be at least");
        await Assert.That(host.StandardError).DoesNotContain("Unhandled exception");
    }

    [Test]
    public async Task Exits_with_code_1_when_migrating_fails()
    {
        var dataDirectory = RunningHost.NewDataDirectory();
        try
        {
            // A table the migrations also create, so migrating fails.
            Directory.CreateDirectory(dataDirectory);
            using (var connection = new SqliteConnection($"Data Source={Path.Combine(dataDirectory, DatabaseLocation.FileName)};Pooling=False"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE Settings (Other INTEGER);";
                command.ExecuteNonQuery();
            }

            await using var host = HostProcess.Start($"--{HostDataDirectory.ConfigurationKey}={dataDirectory}");

            await Assert.That(await host.WaitForExitAsync()).IsEqualTo(1);
            await Assert.That(host.StandardError).Contains(nameof(DatabaseMigrationException));
            await Assert.That(host.StandardError).DoesNotContain("Unhandled exception");
        }
        finally
        {
            RunningHost.DeleteDataDirectory(dataDirectory);
        }
    }
}
