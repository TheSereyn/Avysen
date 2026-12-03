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
