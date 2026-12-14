using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>Document types and page width (#144) in a real browser.</summary>
public class PageTypeAndWidthTests
{
    [Test]
    public async Task A_meeting_opens_with_its_template_and_a_type_change_keeps_it()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var meeting = await pages.CreateAsync("Weekly catch-up", type: DocumentType.Meeting);
        await host.OpenAsync($"/pages/{meeting.Id}");

        var editor = host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" });
        await Assertions.Expect(editor.Locator("h3")).ToHaveTextAsync(["Who's there", "Agenda", "Notes", "Actions"]);
        await Assertions.Expect(host.Page.Locator(".document-type")).ToHaveTextAsync("Meeting");

        await host.Page.Locator("#page-type").SelectOptionAsync("Journal");
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Set type" }).ClickAsync();

        await Assertions.Expect(host.Page.Locator(".document-type")).ToHaveTextAsync("Journal");
        await Assertions.Expect(editor.Locator("h3")).ToHaveTextAsync(["Who's there", "Agenda", "Notes", "Actions"]);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task A_full_width_page_draws_its_text_wider_than_a_readable_one()
    {
        await using var host = await BrowserHost.StartAsync();
        // Readable is a number of characters, so its width follows the platform's font: 700 px on Linux and 726 px on
        // Windows. Full width fills what the margin leaves, which was 1024 px at 1600, so only 298 px wider than
        // readable on Windows. At 1920 it is 1344, well past readable plus 300 on either.
        await host.Page.SetViewportSizeAsync(1920, 900);
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Timetable");
        await host.OpenAsync($"/pages/{page.Id}");
        var editor = host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" });
        var readable = (await editor.BoundingBoxAsync())!.Width;

        await host.Page.GetByLabel("Width").SelectOptionAsync("Full width");
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Set width" }).ClickAsync();

        await Assertions.Expect(host.Page.Locator(".document-editor.full")).ToBeVisibleAsync();
        var full = (await editor.BoundingBoxAsync())!.Width;
        await Assert.That(full).IsGreaterThan(readable + 300);
        await Assert.That((await pages.FindAsync(page.Id))!.Width).IsEqualTo(PageWidth.Full);
    }
}
