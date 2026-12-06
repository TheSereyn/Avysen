using Avysen.Core.Backups;
using Avysen.Core.Captures;
using Avysen.Host.Backups;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;

namespace Avysen.Host.ControlChannel;

/// <summary>
/// Talks to the Electron shell over standard input and output: sends <see cref="ReadyMessage"/>
/// once Kestrel is listening, then the quick capture shortcut and any change to it, and
/// notifications, and asks to be restarted to finish a restore. Takes a backup on <see cref="BackUpNowMessage"/>, and stops the host on
/// <see cref="QuitMessage"/> or when the shell closes the channel.
/// </summary>
internal sealed partial class ControlChannelService(
    ControlChannelStreams streams,
    IServer server,
    IHostApplicationLifetime lifetime,
    CaptureShortcutService captureShortcut,
    BackupService backups,
    ShellNotifications notifications,
    AppRestart restart,
    ILogger<ControlChannelService> logger) : BackgroundService
{
    /// <summary>Messages come from more than one place, so one line is written at a time.</summary>
    private readonly SemaphoreSlim _writing = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        captureShortcut.Changed += SendCaptureShortcutAsync;
        using var notifying = notifications.Connect(SendNotificationAsync);
        using var restarting = restart.Connect(SendRestartAsync);
        try
        {
            await WaitForStartAsync(stoppingToken);
            await SendAsync(new ReadyMessage(ListeningPort()));
            await SendCaptureShortcutAsync(await captureShortcut.GetAsync(stoppingToken));

            // Reading standard input may not observe cancellation, so stop waiting for it
            // when the host stops rather than holding up shutdown.
            var reading = ReadUntilClosedAsync(stoppingToken);
            await Task.WhenAny(reading, Task.Delay(Timeout.Infinite, stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            captureShortcut.Changed -= SendCaptureShortcutAsync;
        }
    }

    private async Task SendCaptureShortcutAsync(Shortcut shortcut)
    {
        try
        {
            await SendAsync(new CaptureShortcutMessage(shortcut.Accelerator));
        }
        catch (IOException exception)
        {
            // The shell has gone, so the host is stopping; the setting itself is saved.
            LogSendFailed(exception);
        }
    }

    private async Task SendNotificationAsync(string title, string body)
    {
        try
        {
            await SendAsync(new NotifyMessage(title, body));
        }
        catch (IOException exception)
        {
            LogSendFailed(exception);
        }
    }

    private async Task SendRestartAsync()
    {
        try
        {
            LogRestart();
            await SendAsync(new RestartMessage());
        }
        catch (IOException exception)
        {
            // The shell has gone, so the host is stopping anyway; the restore is swapped in at the next start.
            LogSendFailed(exception);
        }
    }

    /// <summary>Back up now from the tray. It runs alongside reading, so a quit isn't held up behind it.</summary>
    private async Task BackUpNowAsync(CancellationToken stoppingToken)
    {
        try
        {
            var result = await backups.BackUpAsync(BackupKind.Manual, stoppingToken);
            await SendNotificationAsync(
                "Backup complete",
                result.SecondCopyProblem is { } problem
                    ? $"Your data is backed up, but the copy to your second folder failed. {problem}"
                    : "Your data is backed up.");
        }
        catch (BackupException exception)
        {
            await SendNotificationAsync("Backup failed", exception.Message);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    public override void Dispose()
    {
        _writing.Dispose();
        base.Dispose();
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
        await _writing.WaitAsync();
        try
        {
            await streams.Output.WriteLineAsync(ControlMessages.Serialize(message));
            await streams.Output.FlushAsync();
        }
        finally
        {
            _writing.Release();
        }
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
                case ParsedShellLine { Message: BackUpNowMessage }:
                    LogBackUpNow();
                    _ = BackUpNowAsync(stoppingToken);
                    break;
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not send a message to the shell.")]
    private partial void LogSendFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Asking the shell to restart the host.")]
    private partial void LogRestart();

    [LoggerMessage(Level = LogLevel.Information, Message = "The shell asked for a backup.")]
    private partial void LogBackUpNow();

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
