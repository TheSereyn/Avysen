using Avysen.Core.Export;
using Avysen.Core.Pages;
using Avysen.Data.Export;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>Exporting a page to Markdown (#152) from its row in the tree, in a real browser, without the desktop app.</summary>
public class ExportTests
{
    [Test]
    public async Task What_was_just_typed_is_exported_to_the_data_folder_and_the_app_says_where()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Sowing plan");
        await host.OpenAsync($"/pages/{page.Id}");
        var editor = host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" });
        await editor.ClickAsync();
        await host.Page.Keyboard.TypeAsync("Leeks in *April*");

        // Straight away, before the editor's own save: the export saves first.
        await host.Page.GetByRole(AriaRole.Treeitem, new() { Name = "Sowing plan", Exact = true }).HoverAsync();
        await host.Page.GetByRole(AriaRole.Button, new() { Name = "Actions for Sowing plan" }).ClickAsync();
        await host.Page.GetByRole(AriaRole.Menuitem, new() { Name = "Export to Markdown…" }).ClickAsync();

        var path = Path.Combine(host.DataDirectory, ExportStore.FolderName, "Sowing plan.md");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Status).Filter(new() { HasText = $"Exported to {path}, in Avysen's data folder." })).ToBeVisibleAsync();
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("# Sowing plan\n\nLeeks in *April*\n");
        await Assert.That(host.Services.GetRequiredService<PageExportService>().DefaultFolder).IsEqualTo(Path.GetDirectoryName(path));
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();

        // Nothing went wrong in the pages on the way, such as an export refused for changes that weren't saved.
        await Assert.That(host.Logs.Entries.Where(entry => entry.StartsWith("Warning Avysen.UI.", StringComparison.Ordinal) || entry.StartsWith("Error ", StringComparison.Ordinal) || entry.StartsWith("Critical ", StringComparison.Ordinal))).IsEmpty();
    }
}
