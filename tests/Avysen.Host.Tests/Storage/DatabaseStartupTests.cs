using Avysen.Data.Backups;
using Avysen.Data.Database;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Avysen.Host.Tests.Storage;

public class DatabaseStartupTests
{
    [Test]
    public async Task Creates_the_database_in_the_data_directory_at_start_up()
    {
        await using var host = await RunningHost.StartAsync();

        await Assert.That(File.Exists(Path.Combine(host.DataDirectory, DatabaseLocation.FileName))).IsTrue();
    }

    [Test]
    public async Task Swaps_in_a_staged_restore_before_opening_the_database()
    {
        var dataDirectory = RunningHost.NewDataDirectory();
        try
        {
            // The staged copy is an up-to-date database holding one synthetic setting.
            await using (var first = await RunningHost.StartInAsync(dataDirectory))
            {
                await first.StopAsync();
            }

            var staging = Directory.CreateDirectory(Path.Combine(dataDirectory, PendingRestore.FolderName)).FullName;
            var staged = Path.Combine(staging, BackupArchive.DatabaseEntry);
            using (var connection = new SqliteConnection($"Data Source={Path.Combine(dataDirectory, DatabaseLocation.FileName)};Pooling=False"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = $"VACUUM INTO '{staged}'";
                command.ExecuteNonQuery();
            }

            using (var connection = new SqliteConnection($"Data Source={staged};Pooling=False"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = """
                    INSERT INTO Settings (Id, Key, Value, CreatedAt, UpdatedAt, Revision, IsArchived)
                    VALUES ('0193a000-0000-7000-8000-000000000003', 'synthetic.restored', 'true', 0, 0, 1, 0);
                    """;
                command.ExecuteNonQuery();
            }

            await File.WriteAllTextAsync(Path.Combine(staging, PendingRestore.ReadyMarker), "");

            await using var host = await RunningHost.StartInAsync(dataDirectory);

            await Assert.That(Directory.Exists(staging)).IsFalse();
            using var reading = new SqliteConnection($"Data Source={Path.Combine(dataDirectory, DatabaseLocation.FileName)};Pooling=False");
            reading.Open();
            using var query = reading.CreateCommand();
            query.CommandText = "SELECT COUNT(*) FROM Settings WHERE Key = 'synthetic.restored'";
            await Assert.That(Convert.ToInt32(query.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(1);
        }
        finally
        {
            RunningHost.DeleteDataDirectory(dataDirectory);
        }
    }

    [Test]
    public async Task Does_not_start_serving_when_migrating_fails()
    {
        var dataDirectory = RunningHost.NewDataDirectory();
        try
        {
            Directory.CreateDirectory(dataDirectory);
            using (var connection = new SqliteConnection($"Data Source={Path.Combine(dataDirectory, DatabaseLocation.FileName)};Pooling=False"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE Settings (Other INTEGER);";
                command.ExecuteNonQuery();
            }

            var app = AvysenHost.Create([$"--{Avysen.Host.Storage.DataDirectory.ConfigurationKey}={dataDirectory}"]);

            await Assert.That(() => app.StartAsync()).Throws<DatabaseMigrationException>();

            // Kestrel records the addresses it binds; none means it never started listening.
            var addresses = app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses;
            await Assert.That(addresses).IsEmpty();
            await app.DisposeAsync();
        }
        finally
        {
            RunningHost.DeleteDataDirectory(dataDirectory);
        }
    }
}
