using System.Text;
using Avysen.UI.Layout;
using Avysen.UI.Pages;
using Bunit;
using Microsoft.JSInterop;

namespace Avysen.UI.Tests.Pages;

/// <summary>Exporting a page to Markdown from its screen (#152).</summary>
public class PageExportScreenTests
{
    [Test]
    public async Task Exports_into_the_folder_chosen_and_says_where()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Garden plan");
        var chooser = context.JSInterop.Setup<string?>("avysen.chooseFolder", "export").SetResult("/home/someone/Notes");
        var layout = RenderPage(context, page.Id);

        await layout.Find("button:contains('Export to Markdown…')").ClickAsync(new());

        await Assert.That(chooser.Invocations.Count).IsEqualTo(1);
        var path = Path.Combine("/home/someone/Notes", "Garden plan.md");
        await Assert.That(Encoding.UTF8.GetString(context.ExportStore.Files[path])).IsEqualTo("# Garden plan\n");
        await Assert.That(layout.Find(".toast").TextContent).Contains($"Exported to {path}.");
    }

    [Test]
    public async Task Without_the_desktop_app_exports_into_the_data_folder_and_says_so()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Garden plan");
        context.JSInterop.Setup<string?>("avysen.chooseFolder", "export").SetException(new JSException("avysen is not defined"));
        var layout = RenderPage(context, page.Id);

        await layout.Find("button:contains('Export to Markdown…')").ClickAsync(new());

        var path = Path.Combine(context.ExportStore.DefaultFolder, "Garden plan.md");
        await Assert.That(context.ExportStore.Files.Keys).IsEquivalentTo([path]);
        await Assert.That(layout.Find(".toast").TextContent).Contains($"Exported to {path}, in Avysen's data folder.");
    }

    [Test]
    public async Task Cancelling_the_chooser_exports_nothing()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Garden plan");
        context.JSInterop.Setup<string?>("avysen.chooseFolder", "export").SetResult(null);
        var layout = RenderPage(context, page.Id);

        await layout.Find("button:contains('Export to Markdown…')").ClickAsync(new());

        await Assert.That(context.ExportStore.Files).IsEmpty();
        await Assert.That(layout.FindAll(".toast")).IsEmpty();
    }

    [Test]
    public async Task A_folder_that_cant_be_written_to_says_so_and_nothing_is_left()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Garden plan");
        context.JSInterop.Setup<string?>("avysen.chooseFolder", "export").SetResult("/home/someone/Locked");
        context.ExportStore.FailNextWrite = new UnauthorizedAccessException("Access to /home/someone/Locked is denied.");
        var layout = RenderPage(context, page.Id);

        await layout.Find("button:contains('Export to Markdown…')").ClickAsync(new());

        await Assert.That(layout.Find(".toast").TextContent).Contains("“Garden plan” couldn't be exported. Choose another folder, or try again.");
        await Assert.That(context.ExportStore.Files).IsEmpty();
    }

    private static IRenderedComponent<MainLayout> RenderPage(AppTestContext context, Guid id) =>
        context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<PageView>(new Dictionary<string, object?> { ["Id"] = id })));
}
