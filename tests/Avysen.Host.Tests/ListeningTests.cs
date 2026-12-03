using System.Net;
using System.Net.Sockets;

namespace Avysen.Host.Tests;

public class ListeningTests
{
    [Test]
    public async Task Listens_on_the_IPv4_loopback_address_only()
    {
        await using var host = await RunningHost.StartAsync();

        await Assert.That(host.Address.Host).IsEqualTo("127.0.0.1");
        await Assert.That(await CanConnectAsync(IPAddress.IPv6Loopback, host.Address.Port)).IsFalse();
    }

    [Test]
    public async Task Takes_a_random_free_port_each_time()
    {
        await using var first = await RunningHost.StartAsync();
        await using var second = await RunningHost.StartAsync();

        await Assert.That(first.Address.Port).IsGreaterThan(0);
        await Assert.That(second.Address.Port).IsGreaterThan(0);
        await Assert.That(second.Address.Port).IsNotEqualTo(first.Address.Port);
    }

    [Test]
    public async Task Uses_the_development_port_in_development()
    {
        var port = FreePort();

        await using var host = await RunningHost.StartAsync(
            "--environment", "Development", $"--Avysen:DevelopmentPort={port}");

        await Assert.That(host.Address.Host).IsEqualTo("127.0.0.1");
        await Assert.That(host.Address.Port).IsEqualTo(port);
    }

    [Test]
    public async Task Ignores_the_development_port_outside_development()
    {
        var port = FreePort();

        await using var host = await RunningHost.StartAsync(
            "--environment", "Production", $"--Avysen:DevelopmentPort={port}");

        await Assert.That(host.Address.Port).IsNotEqualTo(port);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task<bool> CanConnectAsync(IPAddress address, int port)
    {
        if (!Socket.OSSupportsIPv6)
        {
            return false;
        }

        using var client = new TcpClient(AddressFamily.InterNetworkV6);
        try
        {
            await client.ConnectAsync(address, port);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
