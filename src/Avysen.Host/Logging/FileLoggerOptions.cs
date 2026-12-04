namespace Avysen.Host.Logging;

/// <summary>
/// Limits for the log files, bound from the <c>Logging:File</c> section of appsettings.json. Levels come
/// from <c>Logging:LogLevel</c>, or <c>Logging:File:LogLevel</c> for the files alone.
/// </summary>
public sealed class FileLoggerOptions
{
    /// <summary>The largest a log file may grow, in bytes, before the next entry starts a new file.</summary>
    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>How many log files to keep. The oldest are deleted when a new file starts.</summary>
    public int RetainedFileCount { get; set; } = 14;
}
