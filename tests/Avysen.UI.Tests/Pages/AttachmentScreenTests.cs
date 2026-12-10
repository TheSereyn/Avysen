using Avysen.Core.Attachments;
using Avysen.UI.Layout;
using Avysen.UI.Pages;
using Bunit;
using Microsoft.JSInterop;

namespace Avysen.UI.Tests.Pages;

/// <summary>Adding images and files to a page (#146).</summary>
public class AttachmentScreenTests
{
    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13];

    [Test]
    public async Task A_page_lets_its_editor_add_files_up_to_100_mb()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Garden");

        context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        var options = context.Editor.Mounts.Invocations["mount"].Single().Arguments[1]!;
        await Assert.That(options.GetType().GetProperty("maxFileSize")!.GetValue(options)).IsEqualTo((long?)AttachmentService.MaxSize);
    }

    [Test]
    public async Task A_file_from_the_editor_is_stored_before_the_editor_is_told_what_to_insert()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Garden");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var editor = screen.FindComponent<DocumentEditor>();

        var image = await editor.InvokeAsync(() => editor.Instance.AttachFileFor(new BytesReference(_png), "garden.png", "image/png", _png.Length));
        var file = await editor.InvokeAsync(() => editor.Instance.AttachFileFor(new BytesReference("synthetic"u8.ToArray()), "C:\\Docs\\manual.pdf", "application/pdf", 9));

        var stored = context.AttachmentStore.Attachments.ToList();
        await Assert.That(image).IsEqualTo(new EditorAttachment(stored[0].Id.ToString("D"), true, "garden.png"));
        await Assert.That(file).IsEqualTo(new EditorAttachment(stored[1].Id.ToString("D"), false, "manual.pdf"));
    }

    [Test]
    public async Task A_file_over_100_mb_is_refused_with_a_clear_message_and_nothing_stored()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Garden");
        var layout = RenderPage(context, page.Id);
        var editor = layout.FindComponent<DocumentEditor>();

        // The island checks the size before sending anything, and says so.
        await editor.InvokeAsync(() => editor.Instance.RefuseFile("holiday film.mov"));
        await Assert.That(layout.Find(".toast").TextContent).Contains("“holiday film.mov” is larger than 100 MB, so it can't be added.");

        // .NET checks again, without reading it.
        var unread = new BytesReference(_png);
        var result = await editor.InvokeAsync(() => editor.Instance.AttachFileFor(unread, "big.iso", "", AttachmentService.MaxSize + 1));
        await Assert.That(result).IsNull();
        await Assert.That(unread.Opened).IsFalse();
        await Assert.That(layout.Find(".toast").TextContent).Contains("“big.iso” is larger than 100 MB");
        await Assert.That(context.AttachmentStore.Attachments).IsEmpty();
    }

    [Test]
    public async Task A_file_that_can_t_be_written_says_so_and_inserts_nothing()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Garden");
        var layout = RenderPage(context, page.Id);
        var editor = layout.FindComponent<DocumentEditor>();
        context.AttachmentStore.FailNextWrite = new IOException("The disk is full.");

        var result = await editor.InvokeAsync(() => editor.Instance.AttachFileFor(new BytesReference(_png), "garden.png", "image/png", _png.Length));

        await Assert.That(result).IsNull();
        await Assert.That(layout.Find(".toast").TextContent).Contains("“garden.png” couldn't be added. Try again.");
        await Assert.That(context.AttachmentStore.Attachments).IsEmpty();
    }

    private static IRenderedComponent<MainLayout> RenderPage(AppTestContext context, Guid id) =>
        context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<PageView>(new Dictionary<string, object?> { ["Id"] = id })));

    /// <summary>A file as the island sends it: a stream .NET opens to read.</summary>
    private sealed class BytesReference(byte[] bytes) : IJSStreamReference
    {
        public bool Opened { get; private set; }

        public long Length => bytes.Length;

        public ValueTask<Stream> OpenReadStreamAsync(long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
        {
            Opened = true;
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
