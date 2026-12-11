using Avysen.Core.Attachments;
using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>Pasted content cleaned up (#151) in a real browser, with hostile fixtures.</summary>
public class PasteTests
{
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    // Each line tries something a page must never hold or run.
    private const string Hostile = """
        <html><head><title>Stolen title</title><meta http-equiv="refresh" content="0;url=https://example.com/"><style>body { display: none }</style>
        <base href="https://example.com/"><link rel="stylesheet" href="https://example.com/x.css"></head><body>
        <p onclick="window.pwned = 1" onmouseover="window.pwned = 1">Keep this text</p>
        <script>window.pwned = 1</script>
        <img src="x" onerror="window.pwned = 1"><img src="https://example.com/tracker.png">
        <iframe src="https://example.com/">Framed fallback</iframe><object data="x.swf">Object fallback</object>
        <svg><script>window.pwned = 1</script><text>Vector text</text></svg><math><mi>Maths text</mi></math>
        <form action="https://example.com/"><textarea>Typed secret</textarea><button>Press me</button><input value="Input value"></form>
        <p><a href="javascript:window.pwned = 1">Bad link</a> <a href=" JaVaScRiPt:window.pwned = 1">Sly link</a>
        <a href="data:text/html,x">Data link</a> <a href="mailto:someone@example.com">Mail link</a>
        <a href="https://example.com/garden" onclick="window.pwned = 1" target="_top" style="color:red">Good link</a></p>
        <marquee>Unknown element text</marquee><custom-thing data-x="1">Custom element text</custom-thing>
        <template><p>Template text</p></template><noscript>No script text</noscript>
        </body></html>
        """;

    [Test]
    public async Task Hostile_markup_is_pasted_as_its_text_and_safe_links_only()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Pasted");
        await OpenAsync(host, page);

        await PasteAsync(host, Hostile);

        var editor = Editor(host);
        await Assertions.Expect(editor).ToContainTextAsync("Keep this text");
        await Assertions.Expect(editor).ToContainTextAsync("Unknown element text");
        await Assertions.Expect(editor).ToContainTextAsync("Custom element text");
        foreach (var text in new[] { "Bad link", "Sly link", "Data link", "Mail link" })
        {
            await Assertions.Expect(editor).ToContainTextAsync(text);
        }

        // Nothing dropped shows, even as text.
        foreach (var text in new[] { "Stolen title", "display: none", "Framed fallback", "Object fallback", "Vector text", "Maths text", "Typed secret", "Press me", "Template text", "No script text" })
        {
            await Assertions.Expect(editor).Not.ToContainTextAsync(text);
        }

        await Assertions.Expect(editor.Locator("a")).ToHaveCountAsync(1);
        await Assertions.Expect(editor.Locator("a")).ToHaveAttributeAsync("href", "https://example.com/garden");
        await Assertions.Expect(editor.Locator("a")).ToHaveAttributeAsync("target", "_blank");
        await Assertions.Expect(editor.Locator("img, iframe, object, svg, math, script, style, textarea, button, input, marquee, custom-thing")).ToHaveCountAsync(0);
        await Assert.That(await editor.EvaluateAsync<int>("element => [...element.querySelectorAll('*')].filter(e => [...e.attributes].some(a => a.name.startsWith('on'))).length")).IsEqualTo(0);

        await editor.BlurAsync();
        var content = await SavedAsync(pages, page, json => json.Contains("Keep this text", StringComparison.Ordinal));
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Saved");
        foreach (var text in new[] { "pwned", "javascript", "tracker", "mailto", "data:" })
        {
            await Assert.That(content.Json).DoesNotContain(text, StringComparison.OrdinalIgnoreCase);
        }

        await Assert.That(await host.Page.EvaluateAsync<bool>("() => window.pwned === undefined")).IsTrue();
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Formatting_written_as_styles_is_kept_without_style_attributes()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("From a word processor");
        await OpenAsync(host, page);

        // As Google Docs copies: everything in a b that a style makes plain, with formatting on spans.
        await PasteAsync(host, """
            <meta charset="utf-8"><b style="font-weight:normal;" id="docs-internal-guid-00000000-0000">
            <p dir="ltr" style="line-height:1.38;margin-top:0pt"><span style="font-size:11pt;font-family:Arial;color:#000000">Plain, </span>
            <span style="font-weight:700">heavy</span><span>, </span><span style="font-style:italic">leaning</span><span> and </span>
            <span style="text-decoration:line-through">struck</span></p>
            <table><tr><td style="text-align:center">Middle</td><td>Side</td></tr></table></b>
            """);

        var editor = Editor(host);
        await Assertions.Expect(editor.Locator("strong")).ToHaveTextAsync("heavy");
        await Assertions.Expect(editor.Locator("em")).ToHaveTextAsync("leaning");
        await Assertions.Expect(editor.Locator("s")).ToHaveTextAsync("struck");
        await Assertions.Expect(editor.Locator("td[data-align='center']")).ToHaveTextAsync("Middle");
        await Assertions.Expect(editor.Locator("[style]:not(table, col)")).ToHaveCountAsync(0);

        await editor.BlurAsync();
        await SavedAsync(pages, page, json => json.Contains("struck", StringComparison.Ordinal));
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Saved");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task An_image_written_into_pasted_markup_becomes_an_attachment()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Pasted picture");
        await OpenAsync(host, page);

        await PasteAsync(host, $"""<p>Before the picture</p><img src="data:image/png;base64,{Png}" alt="Seedlings"><img src="data:image/svg+xml;base64,PHN2Zz48L3N2Zz4="><p>After it</p>""");

        var editor = Editor(host);
        await Assertions.Expect(editor).ToContainTextAsync("After it");
        var image = editor.Locator("img.attachment-image");
        await Assertions.Expect(image).ToHaveCountAsync(1);
        await Assertions.Expect(image).ToHaveJSPropertyAsync("naturalWidth", 1);
        await Assertions.Expect(image).Not.ToHaveAttributeAsync("src", new System.Text.RegularExpressions.Regex("^data:"));
        var id = Guid.Parse((await image.GetAttributeAsync("data-attachment-id"))!);
        var attachment = (await host.Services.GetRequiredService<AttachmentService>().FindAsync(id))!;
        await Assert.That((attachment.Name, attachment.ContentType)).IsEqualTo(("Pasted image.png", "image/png"));

        await editor.BlurAsync();
        var content = await SavedAsync(pages, page, json => json.Contains(id.ToString(), StringComparison.Ordinal));
        await Assert.That(content.Json).Contains($"\"id\":\"{id}\"");
        await Assert.That(content.Json).DoesNotContain("data:");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Text_copied_with_a_picture_of_it_is_pasted_as_text_and_an_image_is_stored_once()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Two ways");
        await OpenAsync(host, page);

        // As a word processor or spreadsheet copies: the text, and a picture of it.
        await PasteAsync(host, "<p>Rows of carrots</p>", withFile: true);
        await Assertions.Expect(Editor(host)).ToContainTextAsync("Rows of carrots");

        // As some apps copy an image: the file, and the same image as data in markup.
        await PasteAsync(host, $"""<img src="data:image/png;base64,{Png}">""", withFile: true);
        await Assertions.Expect(Editor(host).Locator("img.attachment-image")).ToHaveCountAsync(1);
        await Task.Delay(500);
        await Assertions.Expect(Editor(host).Locator("img.attachment-image")).ToHaveCountAsync(1);
        await Assertions.Expect(Editor(host).Locator("img.attachment-image")).ToHaveAttributeAsync("alt", "copied.png");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    public static IEnumerable<(string Html, string Absent)> BeyondTheLimits() =>
    [
        ($"""<p><a href="https://example.com/{new string('a', 2048)}">Kept text</a></p>""", "example.com"),
        ("""<p><a href="https://[bad">Kept text</a></p>""", "[bad"),
        ($"""<p><a href="https://example.com/" title="{new string('t', 1001)}">Kept text</a></p>""", "tttt"),
        ("""<ol type="disc"><li>Kept text</li></ol>""", "disc"),
        ("""<ol start="abc"><li>Kept text</li></ol>""", "\"start\":null"),
        ("""<pre><code class="language-a,b">Kept text</code></pre>""", "a,b"),
        (string.Concat(Enumerable.Repeat("<blockquote>", 60)) + "<p>Kept text</p>" + string.Concat(Enumerable.Repeat("</blockquote>", 60)), "unused"),
        (string.Concat(Enumerable.Repeat("<ul><li>Level", 30)) + " Kept text" + string.Concat(Enumerable.Repeat("</li></ul>", 30)), "unused"),
    ];

    [Test]
    [MethodDataSource(nameof(BeyondTheLimits))]
    public async Task What_a_page_cant_hold_is_pasted_within_its_limits_and_the_page_goes_on_saving(string html, string absent)
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Pasted");
        await OpenAsync(host, page);

        await PasteAsync(host, html);
        await host.Page.Keyboard.TypeAsync(" typed after");
        await Editor(host).BlurAsync();

        var content = await SavedAsync(pages, page, json => json.Contains("typed after", StringComparison.Ordinal));
        await Assert.That(content.Json).Contains("Kept text");
        await Assert.That(content.Json).Contains("typed after");
        await Assert.That(content.Json).DoesNotContain(absent);
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Saved");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Alert)).ToHaveCountAsync(0);

        // What was saved opens again, however deep.
        await OpenAsync(host, page);
        await Assertions.Expect(Editor(host)).ToContainTextAsync("typed after");
    }

    [Test]
    [Arguments("99999999999. First")]
    [Arguments("```a,b code")]
    [Arguments("[site](https://a..b.example/) First")]
    [Arguments("https://a..b.example/ First")]
    public async Task What_a_page_cant_hold_is_kept_within_its_limits_when_typed(string typed)
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Typed");
        await OpenAsync(host, page);

        await Editor(host).FocusAsync();
        await host.Page.Keyboard.TypeAsync(typed);
        await host.Page.Keyboard.TypeAsync(" and the rest");
        await Editor(host).BlurAsync();

        await Assert.That((await SavedAsync(pages, page, json => json.Contains("and the rest", StringComparison.Ordinal))).Json).Contains("and the rest");
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Saved");
    }

    [Test]
    public async Task Undoing_what_was_refused_saves_the_page()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Undone");
        await OpenAsync(host, page);
        await Editor(host).FocusAsync();
        await host.Page.Keyboard.TypeAsync("Typed before");
        await Editor(host).BlurAsync();
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Saved");

        // Only markup made up to look like Avysen's own gets this far.
        await PasteAsync(host, """<div data-task-query data-status="made-up"></div>""");
        await Editor(host).BlurAsync();
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("Undoing the last change may fix it");
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Not saved");

        await Editor(host).FocusAsync();
        await host.Page.Keyboard.PressAsync("Control+z");
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Saved");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Alert)).ToHaveCountAsync(0);

        await host.Page.Keyboard.TypeAsync(" and after");
        await Editor(host).BlurAsync();
        var content = await SavedAsync(pages, page, json => json.Contains("and after", StringComparison.Ordinal));
        await Assert.That(content.Json).Contains("Typed before");
        await Assert.That(content.Json).Contains("and after");
    }

    private static async Task PasteAsync(BrowserHost host, string html, bool withFile = false)
    {
        await Editor(host).FocusAsync();
        await host.Page.EvaluateAsync("""
            ([html, withFile, png]) => {
              const data = new DataTransfer();
              data.setData('text/html', html);
              if (withFile) {
                data.items.add(new File([Uint8Array.from(atob(png), c => c.charCodeAt(0))], 'copied.png', { type: 'image/png' }));
              }
              document.querySelector('.ProseMirror').dispatchEvent(new ClipboardEvent('paste', { clipboardData: data, bubbles: true, cancelable: true }));
            }
            """, new object[] { html, withFile, Png });
    }

    private static async Task OpenAsync(BrowserHost host, LibraryPage page)
    {
        await host.OpenAsync($"/pages/{page.Id}");
        await host.Page.Locator(".ProseMirror").WaitForAsync();
    }

    /// <summary>Waits for the page's stored content to satisfy a condition, as the save is made after the browser's event.</summary>
    private static async Task<PageContent> SavedAsync(PageService pages, LibraryPage page, Func<string, bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var content = await pages.GetContentAsync(page);
            if (condition(content.Json) || DateTime.UtcNow > deadline)
            {
                return content;
            }

            await Task.Delay(50);
        }
    }

    private static ILocator Editor(BrowserHost host) => host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" });

    private static ILocator Status(BrowserHost host) => host.Page.Locator(".save-status");
}
