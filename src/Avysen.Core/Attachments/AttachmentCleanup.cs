namespace Avysen.Core.Attachments;

/// <summary>
/// Removes attachments no page refers to, counting pages in the trash, which can come back. Nothing less than a day
/// old is removed: an upload whose page hasn't saved yet, or an image brought back by undo in a page left open,
/// still has its file.
/// </summary>
public sealed class AttachmentCleanup(IAttachmentStore store, TimeProvider time)
{
    /// <summary>How old an attachment, or a file, must be before it can be removed.</summary>
    public static readonly TimeSpan MinimumAge = TimeSpan.FromHours(24);

    public async Task<AttachmentCleanupResult> RunAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = time.GetUtcNow() - MinimumAge;
        var used = await store.ListUsedAsync(cancellationToken);
        var attachments = await store.ListAsync(cancellationToken);

        var unused = attachments.Where(attachment => !used.Contains(attachment.Id) && attachment.CreatedAt < cutoff).ToList();
        var removedRecords = await store.RemoveUnusedAsync(unused, cancellationToken);

        // A file stays while any record that remains has its bytes, read again after removing, so one added or
        // used meanwhile keeps its file.
        var kept = (await store.ListAsync(cancellationToken)).Select(attachment => attachment.Hash).ToHashSet(StringComparer.Ordinal);
        var files = store.ListFiles()
            .Where(file => file.WrittenAt < cutoff && (file.Incoming || !kept.Contains(file.Name)))
            .ToList();
        var removedFiles = store.RemoveFiles(files, cutoff);

        return new AttachmentCleanupResult(removedRecords, removedFiles);
    }
}

/// <summary>How many attachment records and files a cleanup removed.</summary>
public sealed record AttachmentCleanupResult(int Records, int Files);
