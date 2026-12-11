using Avysen.Core.Attachments;
using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>Images and files in pages (#146), in a real browser.</summary>
public class AttachmentTests
{
    // A synthetic 1 × 1 pixel PNG.
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    [Test]
    public async Task A_pasted_image_is_stored_shown_from_the_app_and_saved_with_the_page()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Garden");
        await OpenAsync(host, page);
        await Editor(host).ClickAsync();

        await host.Page.EvaluateAsync("""
            png => {
              const bytes = Uint8Array.from(atob(png), c => c.charCodeAt(0));
              const data = new DataTransfer();
              data.items.add(new File([bytes], 'garden.png', { type: 'image/png' }));
              document.querySelector('.ProseMirror').dispatchEvent(new ClipboardEvent('paste', { clipboardData: data, bubbles: true, cancelable: true }));
            }
            """, Png);

        var image = Editor(host).Locator("img.attachment-image");
        await Assertions.Expect(image).ToHaveAttributeAsync("alt", "garden.png");
        await Assertions.Expect(image).ToHaveJSPropertyAsync("naturalWidth", 1);
        var id = Guid.Parse((await image.GetAttributeAsync("data-attachment-id"))!);
        var attachment = (await host.Services.GetRequiredService<AttachmentService>().FindAsync(id))!;
        await Assert.That((attachment.Name, attachment.ContentType)).IsEqualTo(("garden.png", "image/png"));
        await WaitForAsync(async () => (await pages.GetLinksFromAsync(page)).Any(link => link.TargetId == id));
        await Assert.That((await pages.GetContentAsync(page)).Json).Contains($"\"id\":\"{id}\"");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task A_dropped_file_is_offered_as_a_download_under_its_name()
    {
        await using var host = await BrowserHost.StartAsync();
        var page = await host.Services.GetRequiredService<PageService>().CreateAsync("Boiler");
        await OpenAsync(host, page);
        await Editor(host).ClickAsync();

        await host.Page.EvaluateAsync("""
            () => {
              const data = new DataTransfer();
              data.items.add(new File(['%PDF-1.7 synthetic manual'], 'Boiler manual.pdf', { type: 'application/pdf' }));
              const target = document.querySelector('.ProseMirror p');
              const box = target.getBoundingClientRect();
              const at = { clientX: box.left + 4, clientY: box.top + 4, dataTransfer: data, bubbles: true, cancelable: true };
              target.dispatchEvent(new DragEvent('dragenter', at));
              target.dispatchEvent(new DragEvent('dragover', at));
              target.dispatchEvent(new DragEvent('drop', at));
            }
            """);

        var link = Editor(host).Locator(".attachment a");
        await Assertions.Expect(link).ToHaveTextAsync("Boiler manual.pdf");
        var download = await host.Page.RunAndWaitForDownloadAsync(() => link.ClickAsync());
        await Assert.That(download.SuggestedFilename).IsEqualTo("Boiler manual.pdf");
        await Assert.That(await File.ReadAllTextAsync((await download.PathAsync())!)).IsEqualTo("%PDF-1.7 synthetic manual");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task The_slash_menu_adds_files_from_the_system_s_chooser()
    {
        await using var host = await BrowserHost.StartAsync();
        var page = await host.Services.GetRequiredService<PageService>().CreateAsync("Garden");
        await OpenAsync(host, page);
        // Listening before anything is typed turns on Playwright's interception of the chooser in good time.
        var chosen = new TaskCompletionSource<IFileChooser>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Page.FileChooser += (_, opened) => chosen.TrySetResult(opened);
        await Editor(host).ClickAsync();
        await host.Page.Keyboard.TypeAsync("/image");
        // The whole list shows the item too, so wait until it is filtered down to it.
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Listbox, new() { Name = "Insert a block" }).GetByRole(AriaRole.Option)).ToHaveTextAsync(["Image or file"]);

        await host.Page.Keyboard.PressAsync("Enter");
        var chooser = await chosen.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await chooser.SetFilesAsync([
            new FilePayload { Name = "garden.png", MimeType = "image/png", Buffer = Convert.FromBase64String(Png) },
            new FilePayload { Name = "notes.txt", MimeType = "text/plain", Buffer = "Synthetic notes"u8.ToArray() },
        ]);

        await Assertions.Expect(Editor(host).Locator("img.attachment-image")).ToHaveAttributeAsync("alt", "garden.png");
        await Assertions.Expect(Editor(host).Locator(".attachment a")).ToHaveTextAsync("notes.txt");
        await Assert.That(chooser.IsMultiple).IsTrue();
    }

    [Test]
    public async Task A_file_over_100_mb_is_refused_before_it_is_sent()
    {
        await using var host = await BrowserHost.StartAsync();
        var page = await host.Services.GetRequiredService<PageService>().CreateAsync("Garden");
        await OpenAsync(host, page);
        await Editor(host).ClickAsync();

        await host.Page.EvaluateAsync("""
            max => {
              const data = new DataTransfer();
              data.items.add(new File([new Uint8Array(max + 1)], 'holiday film.mov', { type: 'video/quicktime' }));
              document.querySelector('.ProseMirror').dispatchEvent(new ClipboardEvent('paste', { clipboardData: data, bubbles: true, cancelable: true }));
            }
            """, AttachmentService.MaxSize);

        await Assertions.Expect(host.Page.GetByRole(AriaRole.Status).Filter(new() { HasText = "“holiday film.mov” is larger than 100 MB, so it can't be added." })).ToBeVisibleAsync();
        await Assertions.Expect(Editor(host).Locator(".attachment, img")).ToHaveCountAsync(0);
        await Assert.That(Directory.Exists(Path.Combine(host.DataDirectory, "attachments"))).IsFalse();
    }

    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!await condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }
    }

    private static async Task OpenAsync(BrowserHost host, LibraryPage page)
    {
        await host.OpenAsync($"/pages/{page.Id}");
        await host.Page.Locator(".ProseMirror").WaitForAsync();
    }

    private static ILocator Editor(BrowserHost host) => host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" });
}
