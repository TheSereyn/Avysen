using Avysen.Host.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Host.Tests.Logging;

public class FileLoggerProviderTests
{
    // UTC 13:30 is 23:30 local time on 4 December, half an hour before a local midnight that UTC does not share.
    private static readonly TimeZoneInfo _zone = TimeZoneInfo.CreateCustomTimeZone("Test+10", TimeSpan.FromHours(10), "Test+10", "Test+10");
    private static readonly DateTimeOffset _lateEvening = new(2026, 12, 4, 13, 30, 0, TimeSpan.Zero);

    private readonly string _directory = Path.Combine(RunningHost.NewDataDirectory(), FileLoggerProvider.FolderName);
    private readonly FakeTimeProvider _time = new(_lateEvening);

    public FileLoggerProviderTests() => _time.SetLocalTimeZone(_zone);

    [After(Test)]
    public void DeleteDirectory() => RunningHost.DeleteDataDirectory(Path.GetDirectoryName(_directory)!);

    [Test]
    public async Task Writes_entries_to_a_file_named_for_the_local_date()
    {
        using (var provider = CreateProvider())
        {
            provider.CreateLogger("Avysen.Example").LogInformation(new EventId(7), "Opened {Count} items", 3);
        }

        await Assert.That(FileNames()).IsEquivalentTo(["avysen-20261204.log"]);
        await Assert.That(ReadLog("avysen-20261204.log"))
            .IsEqualTo("2026-12-04T23:30:00.000+10:00 INFO Avysen.Example[7] Opened 3 items\n");
    }

    [Test]
    public async Task Writes_an_exception_on_the_lines_after_its_entry()
    {
        using (var provider = CreateProvider())
        {
            provider.CreateLogger("Avysen.Example").LogError(new InvalidOperationException("Synthetic failure"), "Could not start");
        }

        var lines = ReadLog("avysen-20261204.log").Split('\n');
        await Assert.That(lines[0]).EndsWith("FAIL Avysen.Example[0] Could not start");
        await Assert.That(lines[1]).IsEqualTo("System.InvalidOperationException: Synthetic failure");
    }

    [Test]
    public async Task Starts_a_new_file_at_local_midnight()
    {
        using (var provider = CreateProvider())
        {
            var logger = provider.CreateLogger("Avysen.Example");
            logger.LogInformation("Before midnight");
            _time.Advance(TimeSpan.FromHours(1));
            logger.LogInformation("After midnight");
        }

        await Assert.That(FileNames()).IsEquivalentTo(["avysen-20261204.log", "avysen-20261205.log"]);
        await Assert.That(ReadLog("avysen-20261204.log")).Contains("Before midnight");
        await Assert.That(ReadLog("avysen-20261205.log")).Contains("After midnight");
    }

    [Test]
    public async Task Starts_a_new_file_when_the_next_entry_would_pass_the_size_cap()
    {
        const int cap = 1024;
        using (var provider = CreateProvider(new FileLoggerOptions { MaxFileSizeBytes = cap, RetainedFileCount = 100 }))
        {
            var logger = provider.CreateLogger("Avysen.Example");
            for (var i = 0; i < 50; i++)
            {
                logger.LogInformation("Synthetic entry {Number:D3} with some padding to fill the file", i);
            }
        }

        var names = FileNames();
        await Assert.That(names.Count).IsGreaterThan(3);
        await Assert.That(names[0]).IsEqualTo("avysen-20261204.log");
        await Assert.That(names[1]).IsEqualTo("avysen-20261204-2.log");
        foreach (var name in names)
        {
            await Assert.That(new FileInfo(Path.Combine(_directory, name)).Length).IsLessThanOrEqualTo(cap);
        }

        // Every entry is kept, in order, across the files.
        var entries = names.OrderBy(Sequence).SelectMany(name => ReadLog(name).Split('\n', StringSplitOptions.RemoveEmptyEntries)).ToList();
        await Assert.That(entries.Count).IsEqualTo(50);
        await Assert.That(entries[^1]).Contains("Synthetic entry 049");
    }

    [Test]
    public async Task Cuts_short_an_entry_too_big_for_a_file_on_its_own()
    {
        using (var provider = CreateProvider(new FileLoggerOptions { MaxFileSizeBytes = 1024 }))
        {
            provider.CreateLogger("Avysen.Example").LogWarning("{Text}", new string('é', 2000));
        }

        var file = new FileInfo(Path.Combine(_directory, "avysen-20261204.log"));
        await Assert.That(file.Length).IsLessThanOrEqualTo(1024);
        await Assert.That(ReadLog(file.Name)).EndsWith("é [truncated]\n");
    }

    [Test]
    public async Task Continues_the_days_newest_file_after_a_restart()
    {
        var options = new FileLoggerOptions { MaxFileSizeBytes = 1024 };
        using (var provider = CreateProvider(options))
        {
            var logger = provider.CreateLogger("Avysen.Example");
            for (var i = 0; i < 12; i++)
            {
                logger.LogInformation("First run entry {Number:D2} with some padding", i);
            }
        }

        var before = FileNames();

        using (var provider = CreateProvider(options))
        {
            provider.CreateLogger("Avysen.Example").LogInformation("Second run");
        }

        await Assert.That(FileNames()).IsEquivalentTo(before);
        await Assert.That(ReadLog(before.OrderBy(Sequence).Last())).EndsWith("Second run\n");
    }

    [Test]
    public async Task Keeps_only_the_retained_number_of_files()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(Path.Combine(_directory, "avysen-20261101.log"), "Older synthetic entry\n");
        await File.WriteAllTextAsync(Path.Combine(_directory, "notes.txt"), "Not a log file\n");

        using (var provider = CreateProvider(new FileLoggerOptions { MaxFileSizeBytes = 1024, RetainedFileCount = 3 }))
        {
            var logger = provider.CreateLogger("Avysen.Example");
            for (var i = 0; i < 60; i++)
            {
                logger.LogInformation("Synthetic entry {Number:D3} with some padding to fill the file", i);
            }
        }

        var logs = FileNames();
        await Assert.That(logs.Count).IsEqualTo(3);
        await Assert.That(logs).DoesNotContain("avysen-20261101.log");
        await Assert.That(logs).DoesNotContain("avysen-20261204.log");
        await Assert.That(ReadLog(logs.OrderBy(Sequence).Last())).Contains("Synthetic entry 059");
        await Assert.That(File.Exists(Path.Combine(_directory, "notes.txt"))).IsTrue();
    }

    [Test]
    public async Task Drops_entries_without_throwing_when_the_folder_cannot_be_written()
    {
        // A file where the logs folder should be.
        Directory.CreateDirectory(Path.GetDirectoryName(_directory)!);
        await File.WriteAllTextAsync(_directory, "");

        using var provider = CreateProvider();
        provider.CreateLogger("Avysen.Example").LogInformation("Nowhere to go");

        await Assert.That(new FileInfo(_directory).Length).IsEqualTo(0);
    }

    private FileLoggerProvider CreateProvider(FileLoggerOptions? options = null) =>
        new(_directory, new FixedOptionsMonitor(options ?? new FileLoggerOptions()), _time);

    /// <summary>The log files, in the order they were started.</summary>
    private List<string> FileNames() =>
        [.. Directory.EnumerateFiles(_directory, "avysen-*.log").Select(Path.GetFileName).OfType<string>().OrderBy(name => name[7..15]).ThenBy(Sequence)];

    private string ReadLog(string name)
    {
        // Open as the provider does, so a file it still holds can be read on Windows.
        using var stream = new FileStream(Path.Combine(_directory, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static int Sequence(string name)
    {
        var dash = name.IndexOf('-', 7);
        return dash < 0 ? 1 : int.Parse(name[(dash + 1)..^4], System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed class FixedOptionsMonitor(FileLoggerOptions options) : IOptionsMonitor<FileLoggerOptions>
    {
        public FileLoggerOptions CurrentValue => options;

        public FileLoggerOptions Get(string? name) => options;

        public IDisposable? OnChange(Action<FileLoggerOptions, string?> listener) => null;
    }
}
