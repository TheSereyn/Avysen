using Avysen.Core.Attachments;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Core.Tests.Attachments;

/// <summary>What cleaning up removes (#147).</summary>
public class AttachmentCleanupTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task Removes_only_what_no_page_uses_and_is_at_least_a_day_old()
    {
        var store = new ScriptedStore();
        var used = store.Add("aa", _now.AddDays(-30), used: true);
        var unused = store.Add("bb", _now.AddHours(-25));
        var young = store.Add("cc", _now.AddHours(-23));
        // Two records with the same bytes: one is used, so the file stays.
        var shared = store.Add("dd", _now.AddDays(-3));
        store.Add("dd", _now.AddDays(-3), used: true);
        store.File("aa", _now.AddDays(-30));
        store.File("bb", _now.AddHours(-25));
        store.File("cc", _now.AddHours(-23));
        store.File("dd", _now.AddDays(-3));
        // Bytes no record has: an upload whose record was never written, and one still arriving.
        store.File("ee", _now.AddDays(-2));
        store.File("ff", _now.AddMinutes(-5));
        store.File("upload-1", _now.AddDays(-2), incoming: true);
        store.File("upload-2", _now.AddMinutes(-1), incoming: true);

        var result = await new AttachmentCleanup(store, new FakeTimeProvider(_now)).RunAsync();

        await Assert.That(store.Records).DoesNotContain(unused);
        await Assert.That(store.Records).DoesNotContain(shared);
        await Assert.That(store.Records).Contains(used);
        await Assert.That(store.Records).Contains(young);
        await Assert.That(store.Files.Select(file => file.Name)).IsEquivalentTo(["aa", "cc", "dd", "ff", "upload-2"]);
        await Assert.That(result).IsEqualTo(new AttachmentCleanupResult(2, 3));
        await Assert.That(store.WrittenBefore).IsEqualTo(_now.AddHours(-24));
    }

    [Test]
    public async Task Removes_nothing_when_everything_is_used_or_new()
    {
        var store = new ScriptedStore();
        store.Add("aa", _now.AddDays(-1), used: true);
        store.Add("bb", _now);
        store.File("aa", _now.AddDays(-1));
        store.File("bb", _now);

        var result = await new AttachmentCleanup(store, new FakeTimeProvider(_now)).RunAsync();

        await Assert.That(result).IsEqualTo(new AttachmentCleanupResult(0, 0));
        await Assert.That(store.Files.Count).IsEqualTo(2);
    }

    private sealed class ScriptedStore : IAttachmentStore
    {
        private readonly HashSet<Guid> _used = [];

        public List<Attachment> Records { get; } = [];

        public List<AttachmentFile> Files { get; } = [];

        public DateTimeOffset? WrittenBefore { get; private set; }

        public Attachment Add(string hash, DateTimeOffset createdAt, bool used = false)
        {
            var attachment = new Attachment { Id = Guid.CreateVersion7(), Hash = hash, Name = "file", CreatedAt = createdAt };
            Records.Add(attachment);
            if (used)
            {
                _used.Add(attachment.Id);
            }

            return attachment;
        }

        public void File(string name, DateTimeOffset writtenAt, bool incoming = false) => Files.Add(new AttachmentFile(name, incoming, writtenAt));

        public Task<IReadOnlyList<Attachment>> ListAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Attachment>>([.. Records]);

        public Task<IReadOnlySet<Guid>> ListUsedAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlySet<Guid>>(_used);

        public IReadOnlyList<AttachmentFile> ListFiles() => [.. Files];

        public Task<int> RemoveUnusedAsync(IReadOnlyCollection<Attachment> attachments, CancellationToken cancellationToken = default) =>
            Task.FromResult(Records.RemoveAll(record => attachments.Contains(record) && !_used.Contains(record.Id)));

        public int RemoveFiles(IReadOnlyCollection<AttachmentFile> files, DateTimeOffset writtenBefore)
        {
            WrittenBefore = writtenBefore;
            return Files.RemoveAll(files.Contains);
        }

        public Task<StoredFile> WriteAsync(Stream content, long maxBytes, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task AddAsync(Attachment attachment, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Attachment?> FindAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Stream? OpenRead(string hash) => throw new NotSupportedException();
    }
}
