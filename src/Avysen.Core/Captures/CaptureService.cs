using Avysen.Core.Pages;
using Avysen.Core.Records;
using Avysen.Core.Tasks;
using Avysen.Core.Time;

namespace Avysen.Core.Captures;

/// <summary>Saves captures to the Inbox and processes them into tasks or pages, or discards them.</summary>
public sealed class CaptureService(ICaptureStore store, TaskService tasks, PageService pages, UserClock clock)
{
    /// <summary>Saves text, and an optional link, to the Inbox. The text is kept exactly as typed.</summary>
    public async Task<Capture> CaptureAsync(string text, string? link = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new RuleException("There's nothing to capture.");
        }

        if (text.Length > Capture.TextMaxLength)
        {
            throw new RuleException($"A capture can be at most {Capture.TextMaxLength:N0} characters.");
        }

        var capture = new Capture { Text = text, Link = CheckLink(link) };
        await store.AddAsync(capture, cancellationToken);
        return capture;
    }

    public Task<Capture?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        store.FindAsync(id, cancellationToken);

    /// <summary>The new captures, oldest first.</summary>
    public Task<IReadOnlyList<Capture>> ListInboxAsync(CancellationToken cancellationToken = default) =>
        store.ListNewAsync(cancellationToken);

    /// <summary>
    /// Creates a task from a new capture and marks the capture processed, in one transaction. The
    /// capture stays as the task's origin.
    /// </summary>
    /// <exception cref="RuleException">The capture isn't new, or the task breaks a rule; nothing was saved.</exception>
    /// <exception cref="RecordConflictException">The capture was changed elsewhere; nothing was saved.</exception>
    public async Task<WorkTask> ProcessIntoTaskAsync(Capture capture, TaskDetails details, CancellationToken cancellationToken = default)
    {
        CheckNew(capture);
        var (task, activity) = await tasks.PrepareAsync(details, cancellationToken);
        await SaveStateAsync(capture, CaptureState.Processed, () => store.ProcessAsync(capture, task, activity, cancellationToken));
        return task;
    }

    /// <summary>
    /// Creates a page from a new capture and marks the capture processed, in one transaction. The page holds
    /// the capture's text after its first line, a paragraph to a line, and its link last. The capture stays as
    /// the page's origin.
    /// </summary>
    /// <param name="capture">A new capture.</param>
    /// <param name="title">The page's title, which <see cref="SuggestTitle"/> gives from the first line.</param>
    /// <param name="areaId">The Area to add the page to, or null for none.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="RuleException">The capture isn't new, the title is empty or too long, or the Area is gone; nothing was saved.</exception>
    /// <exception cref="RecordConflictException">The capture was changed elsewhere; nothing was saved.</exception>
    public async Task<LibraryPage> ProcessIntoPageAsync(Capture capture, string title, Guid? areaId, CancellationToken cancellationToken = default)
    {
        CheckNew(capture);
        var (page, content, areas) = await pages.PrepareAsync(title, areaId, PageDocument(capture), cancellationToken);
        await SaveStateAsync(capture, CaptureState.Processed, () => store.ProcessIntoPageAsync(capture, page, content, areas, cancellationToken));
        return page;
    }

    /// <summary>A page's content from a capture: each line after the first that has text is a paragraph, then the link.</summary>
    public static DocumentNode PageDocument(Capture capture)
    {
        var lines = capture.Text.Split('\n').Select(line => line.TrimEnd('\r').Trim()).Where(line => line.Length > 0).Skip(1);
        var paragraphs = lines.Select(line => DocumentSchema.Paragraph(line)).ToList();
        if (capture.Link is { } link)
        {
            paragraphs.Add(DocumentSchema.Paragraph(link, link));
        }

        return paragraphs.Count > 0 ? new DocumentNode { Type = "doc", Content = paragraphs } : DocumentSchema.Empty();
    }

    /// <summary>Marks a new capture discarded. <see cref="RestoreAsync"/> undoes it.</summary>
    public Task DiscardAsync(Capture capture, CancellationToken cancellationToken = default)
    {
        CheckNew(capture);
        return SaveStateAsync(capture, CaptureState.Discarded, () => store.UpdateAsync(capture, cancellationToken));
    }

    /// <summary>Puts a discarded capture back in the Inbox.</summary>
    public Task RestoreAsync(Capture capture, CancellationToken cancellationToken = default)
    {
        if (capture.State != CaptureState.Discarded)
        {
            throw new RuleException("Only a discarded capture can go back to the Inbox.");
        }

        return SaveStateAsync(capture, CaptureState.New, () => store.UpdateAsync(capture, cancellationToken));
    }

    /// <summary>The capture a task was made from, or null if it was made some other way.</summary>
    public Task<Capture?> FindOriginAsync(WorkTask task, CancellationToken cancellationToken = default) =>
        store.FindOriginAsync(task.Id, cancellationToken);

    /// <summary>The capture a page was made from, or null if it was made some other way.</summary>
    public Task<Capture?> FindOriginAsync(LibraryPage page, CancellationToken cancellationToken = default) =>
        store.FindOriginAsync(page.Id, cancellationToken);

    /// <summary>A title for a task or page made from the capture: its first line, shortened to fit either.</summary>
    public static string SuggestTitle(Capture capture)
    {
        var line = capture.Text.Split('\n').Select(part => part.Trim()).FirstOrDefault(part => part.Length > 0) ?? "";
        var limit = Math.Min(WorkTask.TitleMaxLength, LibraryPage.TitleMaxLength);
        return line.Length <= limit ? line : line[..(limit - 1)].TrimEnd() + "…";
    }

    private static void CheckNew(Capture capture)
    {
        if (capture.State != CaptureState.New)
        {
            throw new RuleException("This capture has already been processed or discarded.");
        }
    }

    private static string? CheckLink(string? link)
    {
        if (string.IsNullOrWhiteSpace(link))
        {
            return null;
        }

        link = link.Trim();
        if (link.Length > Capture.LinkMaxLength
            || !Uri.TryCreate(link, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            throw new RuleException("A link must be a web address starting with http:// or https://.");
        }

        return link;
    }

    /// <summary>Sets the state and saves; if saving fails, the capture is left as it was.</summary>
    private async Task SaveStateAsync(Capture capture, CaptureState state, Func<Task> save)
    {
        var (before, beforeAt) = (capture.State, capture.ProcessedAt);
        capture.State = state;
        capture.ProcessedAt = state == CaptureState.New ? null : clock.UtcNow;
        try
        {
            await save();
        }
        catch
        {
            (capture.State, capture.ProcessedAt) = (before, beforeAt);
            throw;
        }
    }
}
