using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using HostDataDirectory = Avysen.Host.Storage.DataDirectory;

namespace Avysen.Host.Tests;

public class ShutdownTests
{
    [Test]
    public async Task Stops_waiting_for_open_connections_before_the_shell_would_end_it()
    {
        await using var app = AvysenHost.Create([$"--{HostDataDirectory.ConfigurationKey}={RunningHost.NewDataDirectory()}"]);

        var options = app.Services.GetRequiredService<IOptions<HostOptions>>().Value;

        // The shell ends the host forcibly 10 seconds after asking it to quit.
        await Assert.That(options.ShutdownTimeout).IsEqualTo(AvysenHost.ShutdownTimeout);
        await Assert.That(options.ShutdownTimeout).IsLessThanOrEqualTo(TimeSpan.FromSeconds(5));
    }
}
