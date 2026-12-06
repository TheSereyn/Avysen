using System.Net;
using System.Text.Json;

namespace Avysen.Host.Tests.ControlChannel;

/// <summary>Runs the real host executable and talks to it over standard input and output.</summary>
public class ControlChannelProcessTests
{
    private const string ControlChannelOn = "--Avysen:ControlChannel=true";

    [Test]
    public async Task Sends_ready_with_the_port_it_is_serving_on()
    {
        await using var host = HostProcess.Start(ControlChannelOn);

        var port = ReadyPort(await host.ReadLineAsync());

        using var client = await host.SignInAsync(port);
        using var response = await client.GetAsync("/today");
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task Sends_the_quick_capture_shortcut_after_ready()
    {
        await using var host = HostProcess.Start(ControlChannelOn);
        ReadyPort(await host.ReadLineAsync());

        await Assert.That(await host.ReadLineAsync()).IsEqualTo("""{"type":"captureShortcut","accelerator":"Control\u002BAlt\u002BSpace"}""");
    }

    [Test]
    public async Task Backs_up_when_asked_and_says_so()
    {
        await using var host = HostProcess.Start(ControlChannelOn);
        ReadyPort(await host.ReadLineAsync());
        await host.ReadLineAsync();

        await host.SendAsync("""{"type":"backUpNow"}""");

        await Assert.That(await host.ReadLineAsync()).IsEqualTo("""{"type":"notify","title":"Backup complete","body":"Your data is backed up."}""");
        await Assert.That(Directory.GetFiles(Path.Combine(host.DataDirectory, "backups"), "avysen-backup-*-manual.zip")).Count().IsEqualTo(1);

        await host.SendAsync("""{"type":"quit"}""");
        await Assert.That(await host.WaitForExitAsync()).IsEqualTo(0);
    }

    [Test]
    public async Task Quits_cleanly_and_writes_nothing_else_to_standard_output()
    {
        await using var host = HostProcess.Start(ControlChannelOn);
        ReadyPort(await host.ReadLineAsync());
        await host.ReadLineAsync();

        await host.SendAsync("""{"type":"quit"}""");

        await Assert.That(await host.WaitForExitAsync()).IsEqualTo(0);
        await Assert.That(await host.ReadRestOfOutputAsync()).IsEmpty();
        await Assert.That(host.StandardError).Contains("Application is shutting down");
    }

    [Test]
    public async Task Ignores_unknown_and_invalid_messages_and_keeps_serving()
    {
        await using var host = HostProcess.Start(ControlChannelOn);
        var port = ReadyPort(await host.ReadLineAsync());
        await host.ReadLineAsync();

        await host.SendAsync("""{"type":"show-window"}""");
        await host.SendAsync("not json");
        await host.WaitForStandardErrorAsync("Ignored an invalid control message");

        using var client = await host.SignInAsync(port);
        using var response = await client.GetAsync("/today");
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(host.StandardError).Contains("Ignored a control message of unknown type show-window");
        await Assert.That(host.StandardError).DoesNotContain("not json");

        await host.SendAsync("""{"type":"quit"}""");
        await Assert.That(await host.WaitForExitAsync()).IsEqualTo(0);
        await Assert.That(await host.ReadRestOfOutputAsync()).IsEmpty();
    }

    [Test]
    public async Task Stops_when_the_shell_closes_the_channel()
    {
        await using var host = HostProcess.Start(ControlChannelOn);
        ReadyPort(await host.ReadLineAsync());

        host.CloseInput();

        await Assert.That(await host.WaitForExitAsync()).IsEqualTo(0);
    }

    [Test]
    public async Task Logs_to_standard_error_when_the_channel_is_off()
    {
        await using var host = HostProcess.Start();

        await host.WaitForStandardErrorAsync("Now listening on");
        host.CloseInput();

        await Assert.That(host.StandardError).Contains("http://127.0.0.1:");
        await Assert.That(await ReadAvailableOutputAsync(host)).IsEmpty();
    }

    private static async Task<string> ReadAvailableOutputAsync(HostProcess host)
    {
        // The host keeps running without the channel, so read what stdout has without waiting for exit.
        var read = host.ReadLineAsync();
        var finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(1)));
        return finished == read ? await read ?? "" : "";
    }

    private static int ReadyPort(string? line)
    {
        ArgumentNullException.ThrowIfNull(line);
        using var message = JsonDocument.Parse(line);
        if (message.RootElement.GetProperty("type").GetString() != "ready")
        {
            throw new InvalidOperationException("The first message was not ready.");
        }

        return message.RootElement.GetProperty("port").GetInt32();
    }
}
