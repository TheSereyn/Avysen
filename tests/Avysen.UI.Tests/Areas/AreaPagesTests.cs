using Avysen.Core.Areas;
using Avysen.UI.Areas;
using Avysen.UI.Layout;
using Bunit;
using Microsoft.AspNetCore.Components;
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

        var topLevel = layout.FindAll("nav .sidebar-section > .area-tree > li > .area-row > a").Select(link => link.TextContent).ToList();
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
    public async Task An_area_page_shows_its_breadcrumbs_and_sub_areas()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var garden = await context.Areas.CreateAsync("Garden", home.Id);
        await context.Areas.CreateAsync("Shed", garden.Id);

        var page = context.Render<AreaPage>(parameters => parameters.Add(p => p.Id, garden.Id));

        await Assert.That(page.Find("h1").TextContent.Trim()).IsEqualTo("Garden");
        await Assert.That(page.FindAll(".breadcrumbs a").Select(link => link.TextContent)).IsEquivalentTo(["Areas", "Home"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(page.FindAll(".area-list a").Select(link => link.TextContent)).IsEquivalentTo(["Shed"]);
    }

    [Test]
    public async Task An_area_page_renames_the_area()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Hme");
        var page = context.Render<AreaPage>(parameters => parameters.Add(p => p.Id, home.Id));

        page.Find("#area-name").Change("Home");
        page.Find("#area-name").Closest("form")!.Submit();

        await Assert.That(page.Find("h1").TextContent.Trim()).IsEqualTo("Home");
    }

    [Test]
    public async Task The_move_list_offers_only_areas_that_would_not_create_a_cycle()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var garden = await context.Areas.CreateAsync("Garden", home.Id);
        await context.Areas.CreateAsync("Shed", garden.Id);
        await context.Areas.CreateAsync("Work");

        var page = context.Render<AreaPage>(parameters => parameters.Add(p => p.Id, garden.Id));

        var options = page.FindAll("#area-parent option").Select(option => option.TextContent.Trim()).ToList();
        await Assert.That(options).IsEquivalentTo(["Top level", "Home", "Work"]);
    }

    [Test]
    public async Task An_area_page_moves_the_area()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var garden = await context.Areas.CreateAsync("Garden");
        var page = context.Render<AreaPage>(parameters => parameters.Add(p => p.Id, garden.Id));

        page.Find("#area-parent").Change(home.Id.ToString());
        page.Find("#area-parent").Closest("form")!.Submit();

        await Assert.That(page.FindAll(".breadcrumbs a").Select(link => link.TextContent)).IsEquivalentTo(["Areas", "Home"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Deleting_asks_first_names_the_sub_areas_and_goes_back_to_areas()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Areas.CreateAsync("Garden", home.Id);
        var page = context.Render<AreaPage>(parameters => parameters.Add(p => p.Id, home.Id));

        page.Find("button.danger").Click();
        await Assert.That(page.Find("#confirm-delete-text").TextContent.Trim()).IsEqualTo("Move Home and its 1 sub-area to the trash?");
        await Assert.That(await context.Areas.GetTreeAsync()).IsNotEmpty();

        page.Find(".message button.danger").Click();

        await Assert.That(await context.Areas.GetTreeAsync()).IsEmpty();
        await Assert.That(context.Services.GetRequiredService<NavigationManager>().Uri).EndsWith("/areas");
    }

    [Test]
    public async Task Archiving_hides_the_area_and_goes_back_to_areas()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var page = context.Render<AreaPage>(parameters => parameters.Add(p => p.Id, home.Id));

        page.FindAll(".buttons button").Single(button => button.TextContent.Trim() == "Archive").Click();

        await Assert.That(await context.Areas.GetTreeAsync()).IsEmpty();
        await Assert.That(context.Services.GetRequiredService<NavigationManager>().Uri).EndsWith("/areas");
    }

    [Test]
    public async Task Archiving_offers_undo_that_brings_the_area_and_its_sub_areas_back()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Areas.CreateAsync("Garden", home.Id);
        var layout = context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<AreaPage>(new Dictionary<string, object?> { ["Id"] = home.Id })));

        layout.FindAll(".buttons button").Single(button => button.TextContent.Trim() == "Archive").Click();

        await Assert.That(await context.Areas.GetTreeAsync()).IsEmpty();
        await Assert.That(layout.Find(".toast").TextContent).Contains("“Home” archived");

        layout.Find(".toast-action").Click();

        await Assert.That(AreaService.Flatten(await context.Areas.GetTreeAsync()).Select(node => node.Area.Name)).IsEquivalentTo(["Home", "Garden"]);
        layout.WaitForState(() => layout.FindAll(".sidebar a").Any(link => link.TextContent.Contains("Garden")));
        await Assert.That(layout.FindAll(".toast")).IsEmpty();
    }

    [Test]
    public async Task Deleting_asks_first_then_offers_undo()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var layout = context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<AreaPage>(new Dictionary<string, object?> { ["Id"] = home.Id })));

        layout.FindAll(".buttons button").Single(button => button.TextContent.Trim() == "Delete…").Click();
        await Assert.That(layout.FindAll(".toast")).IsEmpty();
        layout.Find(".message button.danger").Click();

        await Assert.That(layout.Find(".toast").TextContent).Contains("“Home” moved to the trash");
        layout.Find(".toast-action").Click();

        await Assert.That((await context.Areas.GetTreeAsync()).Single().Area.Name).IsEqualTo("Home");
    }

    [Test]
    public async Task An_undo_that_conflicts_says_so()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var layout = context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<AreaPage>(new Dictionary<string, object?> { ["Id"] = home.Id })));
        layout.FindAll(".buttons button").Single(button => button.TextContent.Trim() == "Archive").Click();
        context.AreaStore.ChangeElsewhere(home.Id);

        layout.Find(".toast-action").Click();

        await Assert.That(layout.Find(".toast").TextContent).Contains("“Home” was changed somewhere else, so it wasn't unarchived.");
        await Assert.That(await context.Areas.GetTreeAsync()).IsEmpty();
    }

    [Test]
    public async Task A_conflict_is_shown_with_a_way_to_reload()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var page = context.Render<AreaPage>(parameters => parameters.Add(p => p.Id, home.Id));
        context.AreaStore.ChangeElsewhere(home.Id);

        page.Find("#area-name").Change("House");
        page.Find("#area-name").Closest("form")!.Submit();

        await Assert.That(page.Find("[role=alert]").TextContent).Contains("changed somewhere else");
        page.Find("[role=alert] button").Click();
        await Assert.That(page.FindAll("[role=alert]")).IsEmpty();
        await Assert.That(page.Find("h1").TextContent.Trim()).IsEqualTo("Home");
    }

    [Test]
    public async Task An_unknown_area_says_so()
    {
        using var context = new AppTestContext();

        var page = context.Render<AreaPage>(parameters => parameters.Add(p => p.Id, Guid.CreateVersion7()));

        await Assert.That(page.Find("h1").TextContent.Trim()).IsEqualTo("Area not found");
    }

    [Test]
    public async Task Choosing_a_colour_saves_it_and_shows_it_on_the_page_and_in_the_sidebar()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var layout = context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<AreaPage>(new Dictionary<string, object?> { ["Id"] = home.Id })));
        await Assert.That(layout.FindAll("input[type=radio]").Select(radio => radio.Closest("label")!.TextContent.Trim())).IsEquivalentTo(Enum.GetNames<AreaColour>());
        await Assert.That(layout.FindAll("input[type=radio][checked]").Single().GetAttribute("value")).IsEqualTo("Red");

        // A name being typed isn't lost.
        layout.Find("#area-name").Change("House");
        layout.Find("input[type=radio][value=Blue]").Change("Blue");

        await Assert.That((await context.Areas.FindAsync(home.Id))!.Colour).IsEqualTo(AreaColour.Blue);
        await Assert.That(layout.FindAll("h1 .area-colour-blue")).Count().IsEqualTo(1);
        await Assert.That(layout.FindAll("nav .area-tree .area-colour-blue")).Count().IsEqualTo(1);
        await Assert.That(layout.FindAll("input[type=radio][checked]").Single().GetAttribute("value")).IsEqualTo("Blue");
        await Assert.That(layout.Find("#area-name").GetAttribute("value")).IsEqualTo("House");
    }

    [Test]
    public async Task A_colour_that_conflicts_says_so_and_goes_back()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var page = context.Render<AreaPage>(parameters => parameters.Add(p => p.Id, home.Id));
        context.AreaStore.ChangeElsewhere(home.Id);

        page.Find("input[type=radio][value=Blue]").Change("Blue");

        await Assert.That(page.Find("[role=alert]").TextContent).Contains("changed somewhere else");
        await Assert.That(page.FindAll("input[type=radio][checked]").Single().GetAttribute("value")).IsEqualTo("Red");
    }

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
