using Avysen.UI.Areas;
using Avysen.UI.Layout;
using Avysen.UI.Pages;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Avysen.UI.Tests.Areas;

public class AreaPagesTests
{
    [Test]
    public async Task The_sidebar_shows_areas_as_a_nested_tree()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Areas.CreateAsync("Garden", home.Id);
        await context.Areas.CreateAsync("Work");

        var layout = context.Render<MainLayout>();

        var topLevel = layout.FindAll("nav .sidebar-section > .focus-keeper > .area-tree > li > .area-row > a").Select(link => link.TextContent).ToList();
        await Assert.That(topLevel).IsEquivalentTo(["Home", "Work"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(layout.Find("nav .area-tree .area-tree .area-row a").TextContent).IsEqualTo("Garden");
        await Assert.That(layout.Find("nav .area-tree .area-tree .area-row a").GetAttribute("href")).IsEqualTo($"areas/{(await context.Areas.GetTreeAsync())[0].Children[0].Area.Id}");
    }

    [Test]
    public async Task Creating_an_area_shows_it_on_the_page_and_in_the_sidebar()
    {
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<AreasPage>()));
        await Assert.That(layout.Find(".empty-state").TextContent).Contains("No areas yet");

        layout.Find("#new-area-name").Change("  Health ");
        layout.Find("#new-area-name-form").Submit();

        await Assert.That(layout.Find(".area-list a").TextContent).IsEqualTo("Health");
        await Assert.That(layout.Find("nav .area-tree .area-row a").TextContent).IsEqualTo("Health");
        await Assert.That(layout.Find("#new-area-name").GetAttribute("value")).IsEqualTo("");
    }

    [Test]
    public async Task Creating_an_area_without_a_name_shows_why()
    {
        using var context = new AppTestContext();
        var page = context.Render<AreasPage>();

        page.Find("#new-area-name-form").Submit();

        await Assert.That(page.Find("[role=alert]").TextContent.Trim()).IsEqualTo("An area needs a name.");
    }

    [Test]
    public async Task An_area_shows_its_breadcrumbs_and_sub_areas()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var garden = await context.Areas.CreateAsync("Garden", home.Id);
        await context.Areas.CreateAsync("Shed", garden.Id);

        var page = RenderArea(context, garden.Id);

        await Assert.That(page.Find("h1").TextContent.Trim()).IsEqualTo("Garden");
        await Assert.That(page.FindAll(".breadcrumbs a").Select(link => link.TextContent)).IsEquivalentTo(["Areas", "Home"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(page.FindAll(".area-list a").Select(link => link.TextContent)).IsEquivalentTo(["Shed"]);
    }

    [Test]
    public async Task An_area_has_no_pages_or_manage_sections_since_its_margin_and_menu_do_that()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");

        var page = RenderArea(context, home.Id);

        await Assert.That(page.FindAll("section h2").Single().TextContent).Contains("Open tasks");
        await Assert.That(page.FindAll("#area-name, #area-parent, input[type=radio]")).IsEmpty();
    }

    [Test]
    public async Task An_unknown_area_says_so()
    {
        using var context = new AppTestContext();

        var page = RenderArea(context, Guid.CreateVersion7());

        await Assert.That(page.Find("h1").TextContent.Trim()).IsEqualTo("Area not found");
    }

    [Test]
    public async Task An_areas_name_is_shown_with_its_colour_in_its_title_and_in_the_sidebar()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var layout = context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<PageView>(new Dictionary<string, object?> { ["AreaId"] = home.Id })));

        await Assert.That(layout.FindAll("h1 .area-colour-red")).Count().IsEqualTo(1);
        await Assert.That(layout.FindAll("nav .area-tree .area-colour-red")).Count().IsEqualTo(1);
    }

    private static IRenderedComponent<PageView> RenderArea(AppTestContext context, Guid areaId, Guid? pageId = null) =>
        context.Render<PageView>(parameters => parameters.Add(p => p.AreaId, areaId).Add(p => p.Id, pageId));

    [Test]
    public async Task Areas_show_their_colours_in_the_areas_list_and_in_task_rows()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var garden = await context.Areas.CreateAsync("Garden", home.Id);
        await context.Tasks.CreateAsync("Mow the lawn", garden.Id);

        await Assert.That(context.Render<AreasPage>().Find(".area-list ul ul .area-colour-amber").TextContent).IsEqualTo("Garden");
        await Assert.That(context.Render<Avysen.UI.Tasks.AllTasksPage>().Find(".task-row .area-colour-amber").TextContent).IsEqualTo("Garden");
    }
}
