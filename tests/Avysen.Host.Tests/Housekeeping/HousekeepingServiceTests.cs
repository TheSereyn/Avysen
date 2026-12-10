using Avysen.Core.Attachments;
using Avysen.Host.Housekeeping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Host.Tests.Housekeeping;

/// <summary>The hourly housekeeping (#147).</summary>
public sealed class HousekeepingServiceTests : IDisposable
{
    private static readonly DateTimeOffset _start = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private readonly TimerCountingTimeProvider _time = new(_start);
    private readonly CountingStore _store = new();
    private readonly ListLogger _logger = new();
    private readonly HousekeepingService _service;

    public HousekeepingServiceTests() =>
        _service = new HousekeepingService(new AttachmentCleanup(_store, _time), _time, _logger);

    public void Dispose() => _service.Dispose();

    [Test]
    public async Task Runs_as_the_host_starts_and_every_hour_after()
    {
        // Each run ends by waiting an hour; the clock moves only once that wait has begun.
        await _service.StartAsync(CancellationToken.None);
        await Until(() => _store.Runs == 1 && _time.Timers == 1);

        _time.Advance(TimeSpan.FromMinutes(59));
        await Task.Delay(50);
        await Assert.That(_store.Runs).IsEqualTo(1);

        _time.Advance(TimeSpan.FromMinutes(1));
        await Until(() => _store.Runs == 2 && _time.Timers == 2);
        _time.Advance(TimeSpan.FromHours(1));
        await Until(() => _store.Runs == 3);
        await _service.StopAsync(CancellationToken.None);
    }

    [Test]
    public async Task Logs_what_it_removed_as_counts_and_a_failure_by_its_kind_only()
    {
        _store.Unused = new Attachment { Id = Guid.CreateVersion7(), Hash = "aa", Name = "Private letter.pdf", CreatedAt = _start.AddDays(-2) };

        await _service.RunOnceAsync(CancellationToken.None);
        _store.Failure = new IOException("/home/someone/.var/app/attachments is not readable");
        await _service.RunOnceAsync(CancellationToken.None);

        await Assert.That(_logger.Messages).IsEquivalentTo([
            "Removed 1 unused attachment record(s) and 0 file(s).",
            "Housekeeping failed: IOException. It will try again in an hour.",
        ]);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var attempt = 0; !condition() && attempt < 200; attempt++)
        {
            await Task.Delay(10);
        }

        await Assert.That(condition()).IsTrue();
    }

    /// <summary>A fake clock that counts the waits started on it.</summary>
    private sealed class TimerCountingTimeProvider(DateTimeOffset start) : FakeTimeProvider(start)
    {
        private int _timers;

        public int Timers => Volatile.Read(ref _timers);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            Interlocked.Increment(ref _timers);
            return timer;
        }
    }

    private sealed class CountingStore : IAttachmentStore
    {
        private int _runs;

        public int Runs => Volatile.Read(ref _runs);

        public Attachment? Unused { get; set; }

        public Exception? Failure { get; set; }

        public Task<IReadOnlySet<Guid>> ListUsedAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _runs);
            return Failure is { } failure ? Task.FromException<IReadOnlySet<Guid>>(failure) : Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());
        }

        public Task<IReadOnlyList<Attachment>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Attachment>>(Unused is { } unused ? [unused] : []);

        public Task<int> RemoveUnusedAsync(IReadOnlyCollection<Attachment> attachments, CancellationToken cancellationToken = default)
        {
            var removed = attachments.Count;
            Unused = null;
            return Task.FromResult(removed);
        }

        public IReadOnlyList<AttachmentFile> ListFiles() => [];

        public int RemoveFiles(IReadOnlyCollection<AttachmentFile> files, DateTimeOffset writtenBefore) => 0;

        public Task<StoredFile> WriteAsync(Stream content, long maxBytes, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task AddAsync(Attachment attachment, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Attachment?> FindAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Stream? OpenRead(string hash) => throw new NotSupportedException();
    }

    private sealed class ListLogger : ILogger<HousekeepingService>
    {
        private readonly List<string> _messages = [];

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_messages)
                {
                    return [.. _messages];
                }
            }
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_messages)
            {
                _messages.Add(formatter(state, exception));
            }
        }
    }
}
