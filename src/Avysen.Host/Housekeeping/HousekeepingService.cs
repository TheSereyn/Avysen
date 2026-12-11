using Avysen.Core.Attachments;

namespace Avysen.Host.Housekeeping;

/// <summary>
/// Tidies the data directory as the host starts and every hour after: for now, it removes attachments no page refers
/// to. It logs only counts, never names.
/// </summary>
public sealed partial class HousekeepingService(AttachmentCleanup attachments, TimeProvider time, ILogger<HousekeepingService> logger) : BackgroundService
{
    /// <summary>How long between one run and the next.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await RunOnceAsync(stoppingToken);
                await Task.Delay(Interval, time, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>Runs every job once. A job that fails is logged and tried again at the next run.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            var removed = await attachments.RunAsync(cancellationToken);
            if (removed.Records > 0 || removed.Files > 0)
            {
                LogAttachmentsRemoved(removed.Records, removed.Files);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogFailed(exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Records} unused attachment record(s) and {Files} file(s).")]
    private partial void LogAttachmentsRemoved(int records, int files);

    // Only the kind of failure: an exception's message can hold a path, which can be personal.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Housekeeping failed: {Failure}. It will try again in an hour.")]
    private partial void LogFailed(string failure);
}
