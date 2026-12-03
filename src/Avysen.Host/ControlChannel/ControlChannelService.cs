using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;

namespace Avysen.Host.ControlChannel;

/// <summary>
/// Talks to the Electron shell over standard input and output: sends <see cref="ReadyMessage"/>
/// once Kestrel is listening, and stops the host on <see cref="QuitMessage"/> or when the shell
/// closes the channel.
/// </summary>
internal sealed partial class ControlChannelService(
    ControlChannelStreams streams,
    IServer server,
    IHostApplicationLifetime lifetime,
    ILogger<ControlChannelService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await WaitForStartAsync(stoppingToken);
            await SendAsync(new ReadyMessage(ListeningPort()));

            // Reading standard input may not observe cancellation, so stop waiting for it
            // when the host stops rather than holding up shutdown.
            var reading = ReadUntilClosedAsync(stoppingToken);
            await Task.WhenAny(reading, Task.Delay(Timeout.Infinite, stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task WaitForStartAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        await started.Task.WaitAsync(stoppingToken);
    }

    private int ListeningPort()
    {
        var address = server.Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single();
        return new Uri(address).Port;
    }

    private async Task SendAsync(HostMessage message)
    {
        await streams.Output.WriteLineAsync(ControlMessages.Serialize(message));
        await streams.Output.FlushAsync();
    }

    private async Task ReadUntilClosedAsync(CancellationToken stoppingToken)
    {
        while (await streams.Input.ReadLineAsync(stoppingToken) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            switch (ControlMessages.Parse(line))
            {
                case ParsedShellLine { Message: QuitMessage }:
                    LogQuit();
                    lifetime.StopApplication();
                    return;
                case ParsedShellLine parsed:
                    LogUnhandled(parsed.Message.GetType().Name);
                    break;
                case UnknownShellLine unknown:
                    LogUnknown(unknown.Type);
                    break;
                case InvalidShellLine invalid:
                    LogInvalid(invalid.Reason);
                    break;
            }
        }

        LogClosed();
        lifetime.StopApplication();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The shell asked the host to quit.")]
    private partial void LogQuit();

    [LoggerMessage(Level = LogLevel.Information, Message = "The shell closed the control channel; stopping.")]
    private partial void LogClosed();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored a control message of unknown type {Type}.")]
    private partial void LogUnknown(string type);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored a control message the host does not handle: {MessageType}.")]
    private partial void LogUnhandled(string messageType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored an invalid control message. {Reason}")]
    private partial void LogInvalid(string reason);
}
