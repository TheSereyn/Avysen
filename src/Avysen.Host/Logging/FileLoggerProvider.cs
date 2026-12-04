using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace Avysen.Host.Logging;

/// <summary>
/// Writes log entries to daily files in the logs folder: <c>avysen-20261204.log</c>, then
/// <c>avysen-20261204-2.log</c> and so on when a file reaches its size cap. Days follow the local
/// date. Each entry is flushed as it is written so the files are complete after a crash. Logging
/// never throws: if the folder cannot be written, entries are dropped.
/// </summary>
[ProviderAlias("File")]
public sealed partial class FileLoggerProvider : ILoggerProvider
{
    /// <summary>The folder inside the data directory that holds the log files.</summary>
    public const string FolderName = "logs";

    private const string TruncatedMarker = " [truncated]";

    private static readonly Encoding _utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly string _directory;
    private readonly IOptionsMonitor<FileLoggerOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock = new();

    private FileStream? _file;
    private DateOnly _fileDate;
    private int _fileSequence;
    private bool _disposed;

    public FileLoggerProvider(string directory, IOptionsMonitor<FileLoggerOptions> options, TimeProvider timeProvider)
    {
        _directory = directory;
        _options = options;
        _timeProvider = timeProvider;
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            CloseFile();
        }
    }

    /// <summary>The file name for a day and its position in that day's sequence, starting at 1.</summary>
    public static string FileName(DateOnly date, int sequence) =>
        sequence == 1
            ? $"avysen-{date:yyyyMMdd}.log"
            : $"avysen-{date:yyyyMMdd}-{sequence.ToString(CultureInfo.InvariantCulture)}.log";

    internal void Write(string category, LogLevel level, EventId eventId, string message, Exception? exception)
    {
        var now = _timeProvider.GetLocalNow();
        var entry = FormatEntry(now, category, level, eventId, message, exception);

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                WriteEntry(DateOnly.FromDateTime(now.DateTime), entry);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // There is nowhere to report a failure to log. Drop the entry and try a fresh file next time.
                CloseFile();
            }
        }
    }

    private void WriteEntry(DateOnly today, string entry)
    {
        var options = _options.CurrentValue;
        var maxSize = Math.Max(options.MaxFileSizeBytes, 1024);
        var bytes = Encode(entry, maxSize);

        if (_file is null || today != _fileDate)
        {
            OpenLatestFileFor(today, options.RetainedFileCount);
        }

        if (_file!.Length > 0 && _file.Length + bytes.Length > maxSize)
        {
            OpenFile(today, _fileSequence + 1, options.RetainedFileCount);
        }

        _file!.Write(bytes);
        _file.Flush();
    }

    /// <summary>Continues the day's newest file, as after a restart, or starts the day's first file.</summary>
    private void OpenLatestFileFor(DateOnly date, int retainedFileCount)
    {
        var latest = ExistingFiles()
            .Where(file => file.Date == date)
            .Select(file => file.Sequence)
            .DefaultIfEmpty(1)
            .Max();
        OpenFile(date, latest, retainedFileCount);
    }

    private void OpenFile(DateOnly date, int sequence, int retainedFileCount)
    {
        CloseFile();
        Directory.CreateDirectory(_directory);

        // Others may read the file, or delete it, while it is open.
        _file = new FileStream(
            Path.Combine(_directory, FileName(date, sequence)),
            FileMode.Append,
            FileAccess.Write,
            FileShare.ReadWrite | FileShare.Delete);
        _fileDate = date;
        _fileSequence = sequence;

        DeleteOldFiles(retainedFileCount);
    }

    private void DeleteOldFiles(int retainedFileCount)
    {
        var current = (_fileDate, _fileSequence);
        var old = ExistingFiles()
            .Where(file => (file.Date, file.Sequence) != current)
            .OrderByDescending(file => file.Date)
            .ThenByDescending(file => file.Sequence)
            .Skip(Math.Max(retainedFileCount, 1) - 1);

        foreach (var file in old)
        {
            try
            {
                File.Delete(file.Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Still open elsewhere; the next new file tries again.
            }
        }
    }

    private IEnumerable<LogFile> ExistingFiles()
    {
        if (!Directory.Exists(_directory))
        {
            yield break;
        }

        foreach (var path in Directory.EnumerateFiles(_directory, "avysen-*.log"))
        {
            var match = LogFileName().Match(Path.GetFileName(path));
            if (match.Success
                && DateOnly.TryParseExact(match.Groups["date"].Value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                var sequence = match.Groups["sequence"].Success
                    ? int.Parse(match.Groups["sequence"].Value, CultureInfo.InvariantCulture)
                    : 1;
                yield return new LogFile(path, date, sequence);
            }
        }
    }

    private void CloseFile()
    {
        _file?.Dispose();
        _file = null;
    }

    private static string FormatEntry(DateTimeOffset time, string category, LogLevel level, EventId eventId, string message, Exception? exception)
    {
        var entry = new StringBuilder()
            .Append(time.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture))
            .Append(' ')
            .Append(LevelName(level))
            .Append(' ')
            .Append(category)
            .Append('[')
            .Append(eventId.Id.ToString(CultureInfo.InvariantCulture))
            .Append("] ")
            .Append(message)
            .Append('\n');

        if (exception is not null)
        {
            entry.Append(exception.ToString().ReplaceLineEndings("\n")).Append('\n');
        }

        return entry.ToString();
    }

    /// <summary>The entry as UTF-8, cut short if it would not fit in an empty file on its own.</summary>
    private static byte[] Encode(string entry, long maxSize)
    {
        var bytes = _utf8.GetBytes(entry);
        if (bytes.Length <= maxSize)
        {
            return bytes;
        }

        var suffix = _utf8.GetBytes(TruncatedMarker + "\n");
        var keep = (int)maxSize - suffix.Length;

        // Do not cut a multi-byte character in half.
        while (keep > 0 && (bytes[keep] & 0xC0) == 0x80)
        {
            keep--;
        }

        return [.. bytes.AsSpan(0, keep), .. suffix];
    }

    private static string LevelName(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRCE",
        LogLevel.Debug => "DBUG",
        LogLevel.Information => "INFO",
        LogLevel.Warning => "WARN",
        LogLevel.Error => "FAIL",
        LogLevel.Critical => "CRIT",
        _ => "NONE",
    };

    [GeneratedRegex(@"^avysen-(?<date>\d{8})(-(?<sequence>\d+))?\.log$")]
    private static partial Regex LogFileName();

    private sealed record LogFile(string Path, DateOnly Date, int Sequence);

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            provider.Write(category, logLevel, eventId, formatter(state, exception), exception);
        }
    }
}
