using AngleSharp.Dom;
using Avysen.Core.Areas;
using Avysen.UI.Areas;
using Avysen.UI.Layout;
using Avysen.UI.Pages;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Avysen.UI.Tests.Areas;

/// <summary>Making, setting up, moving, archiving and deleting areas from the sidebar, and from the Areas page in the rail (#198).</summary>
public class ManageAreasTests
{
    [Test]
    public async Task The_Areas_link_has_a_button_for_a_new_area()
    {
        using var context = new AppTestContext();

        var layout = context.Render<MainLayout>();

        var button = Row(layout, "Areas").QuerySelector("button")!;
        await Assert.That(button.GetAttribute("aria-label")).IsEqualTo("New area");
        await Assert.That(button.ParentElement!.ClassList.Contains("row-actions")).IsTrue();
    }

    [Test]
    public async Task The_new_area_dialog_makes_a_top_level_area_in_the_next_colour()
    {
        using var context = new AppTestContext();
        await context.Areas.CreateAsync("Home");
        var layout = context.Render<MainLayout>();

        Row(layout, "Areas").QuerySelector("button")!.Click();

        await Assert.That(layout.Find("[role=dialog] h2").TextContent).IsEqualTo("New area");
        await Assert.That(layout.Find("[role=dialog] input[type=radio][checked]").GetAttribute("value")).IsEqualTo("Amber");
        await Assert.That(layout.Find("#area-settings-parent").GetAttribute("value")).IsEqualTo("");
        await Assert.That(layout.Find(".app-body").HasAttribute("inert")).IsTrue();

        layout.Find("#area-settings-name").Change("  Work ");
        layout.Find("input[type=radio][value=Blue]").Change("Blue");
        layout.Find("[role=dialog] form").Submit();

        var work = (await context.Areas.GetTreeAsync()).Single(node => node.Area.Name == "Work").Area;
        await Assert.That(work.Colour).IsEqualTo(AreaColour.Blue);
        await Assert.That(work.ParentId).IsNull();
        await Assert.That(layout.FindAll("[role=dialog]")).IsEmpty();
        await Assert.That(layout.Find(".app-body").HasAttribute("inert")).IsFalse();
        await Assert.That(Row(layout, "Work")).IsNotNull();
    }

    [Test]
    public async Task New_area_inside_opens_the_dialog_inside_that_area()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var layout = context.Render<MainLayout>();

        Choose(layout, "Home", "New area inside");

        await Assert.That(layout.Find("#area-settings-parent").GetAttribute("value")).IsEqualTo(home.Id.ToString());

        layout.Find("#area-settings-name").Change("Garden");
        layout.Find("[role=dialog] form").Submit();

        await Assert.That((await context.Areas.GetTreeAsync()).Single().Children.Single().Area.Name).IsEqualTo("Garden");
        await Assert.That(layout.FindAll("nav .area-tree .area-tree .area-row")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task A_new_area_without_a_name_says_so_and_the_dialog_stays_open()
    {
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>();
        Row(layout, "Areas").QuerySelector("button")!.Click();

        layout.Find("[role=dialog] form").Submit();

        await Assert.That(layout.Find("[role=dialog] [role=alert]").TextContent.Trim()).IsEqualTo("An area needs a name.");
        await Assert.That(await context.Areas.GetTreeAsync()).IsEmpty();
    }

    [Test]
    public async Task Each_area_has_a_menu_with_the_five_actions()
    {
        using var context = new AppTestContext();
        await context.Areas.CreateAsync("Home");
        var layout = context.Render<MainLayout>();

        var button = Row(layout, "Home").QuerySelector("button")!;
        await Assert.That(button.GetAttribute("aria-label")).IsEqualTo("Actions for Home");
        button.Click();

        await Assert.That(layout.FindAll("[role=menuitem]").Select(item => item.TextContent.Trim()))
            .IsEquivalentTo(["Settings…", "New area inside", "Move to…", "Archive", "Delete"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(layout.Find("[role=menuitem].danger").TextContent.Trim()).IsEqualTo("Delete");
    }

    [Test]
    public async Task Settings_change_the_name_colour_and_parent_together()
    {
        using var context = new AppTestContext();
        var work = await context.Areas.CreateAsync("Work");
        var garden = await context.Areas.CreateAsync("Gardn");
        var layout = context.Render<MainLayout>();

        Choose(layout, "Gardn", "Settings…");

        await Assert.That(layout.Find("[role=dialog] h2").TextContent).IsEqualTo("Gardn settings");
        await Assert.That(layout.Find("#area-settings-name").GetAttribute("value")).IsEqualTo("Gardn");
        await Assert.That(layout.Find("[role=dialog] input[type=radio][checked]").GetAttribute("value")).IsEqualTo(garden.Colour.ToString());
        await Assert.That(layout.FindAll("#area-settings-parent option").Select(option => option.TextContent.Trim())).IsEquivalentTo(["Nothing: a top-level area", "Work"]);

        layout.Find("#area-settings-name").Change("Garden");
        layout.Find("input[type=radio][value=Purple]").Change("Purple");
        layout.Find("#area-settings-parent").Change(work.Id.ToString());
        layout.Find("[role=dialog] form").Submit();

        var saved = (await context.Areas.GetTreeAsync()).Single().Children.Single().Area;
        await Assert.That((saved.Name, saved.Colour, saved.ParentId)).IsEqualTo(("Garden", AreaColour.Purple, (Guid?)work.Id));
        await Assert.That(layout.FindAll("[role=dialog]")).IsEmpty();
        await Assert.That(layout.FindAll("nav .area-tree .area-tree .area-colour-purple")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task The_settings_of_an_area_cannot_put_it_inside_itself()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Areas.CreateAsync("Garden", home.Id);
        await context.Areas.CreateAsync("Work");
        var layout = context.Render<MainLayout>();

        Choose(layout, "Home", "Settings…");

        await Assert.That(layout.FindAll("#area-settings-parent option").Select(option => option.TextContent.Trim())).IsEquivalentTo(["Nothing: a top-level area", "Work"]);
    }

    [Test]
    [Arguments("cancel")]
    [Arguments("escape")]
    public async Task Cancelling_the_settings_changes_nothing(string how)
    {
        using var context = new AppTestContext();
        await context.Areas.CreateAsync("Home");
        var layout = context.Render<MainLayout>();
        Choose(layout, "Home", "Settings…");
        layout.Find("#area-settings-name").Change("House");

        if (how == "cancel")
        {
            layout.FindAll("[role=dialog] .buttons button").Single(button => button.TextContent.Trim() == "Cancel").Click();
        }
        else
        {
            layout.Find(".backdrop").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        }

        await Assert.That(layout.FindAll("[role=dialog]")).IsEmpty();
        await Assert.That((await context.Areas.GetTreeAsync()).Single().Area.Name).IsEqualTo("Home");
    }

    [Test]
    public async Task Settings_of_an_area_changed_elsewhere_say_so_and_keep_the_dialog_open()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var layout = context.Render<MainLayout>();
        Choose(layout, "Home", "Settings…");
        context.AreaStore.ChangeElsewhere(home.Id);

        layout.Find("#area-settings-name").Change("House");
        layout.Find("[role=dialog] form").Submit();

        await Assert.That(layout.Find("[role=dialog] [role=alert]").TextContent).Contains("changed somewhere else");
        await Assert.That(context.AreaStore.All.Single().Name).IsEqualTo("Home");
    }

    [Test]
    public async Task Move_to_offers_the_top_level_and_every_area_except_the_area_and_its_sub_areas()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var garden = await context.Areas.CreateAsync("Garden", home.Id);
        await context.Areas.CreateAsync("Shed", garden.Id);
        await context.Areas.CreateAsync("Work");
        var layout = context.Render<MainLayout>();

        Choose(layout, "Garden", "Move to…");

        await Assert.That(layout.Find("[role=dialog] h2").TextContent).IsEqualTo("Move “Garden” to…");
        await Assert.That(layout.FindAll("#move-area-parent option").Select(option => option.TextContent.Trim())).IsEquivalentTo(["The top level", "Home", "Work"]);
        await Assert.That(layout.Find("#move-area-parent").GetAttribute("value")).IsEqualTo(home.Id.ToString());
    }

    [Test]
    public async Task Move_to_moves_the_area_inside_another_and_back_to_the_top_level()
    {
        using var context = new AppTestContext();
        var work = await context.Areas.CreateAsync("Work");
        await context.Areas.CreateAsync("Garden");
        var layout = context.Render<MainLayout>();

        Choose(layout, "Garden", "Move to…");
        layout.Find("#move-area-parent").Change(work.Id.ToString());
        layout.Find("[role=dialog] form").Submit();

        await Assert.That((await context.Areas.GetTreeAsync()).Single().Children.Single().Area.Name).IsEqualTo("Garden");
        await Assert.That(layout.FindAll("[role=dialog]")).IsEmpty();

        Choose(layout, "Garden", "Move to…");
        layout.Find("#move-area-parent").Change("");
        layout.Find("[role=dialog] form").Submit();

        await Assert.That((await context.Areas.GetTreeAsync()).Select(node => node.Area.Name)).IsEquivalentTo(["Garden", "Work"]);
    }

    [Test]
    public async Task Dragging_an_area_onto_another_moves_it_inside()
    {
        using var context = new AppTestContext();
        var work = await context.Areas.CreateAsync("Work");
        await context.Areas.CreateAsync("Garden");
        var layout = context.Render<MainLayout>();

        Row(layout, "Garden").DragStart();
        Row(layout, "Work").DragEnter();
        await Assert.That(Row(layout, "Work").ClassList.Contains("over")).IsTrue();
        Row(layout, "Work").Drop();

        await Assert.That((await context.Areas.GetTreeAsync()).Single().Children.Single().Area.Name).IsEqualTo("Garden");
        await Assert.That((await context.Areas.FindAsync(work.Id))!.ParentId).IsNull();
    }

    [Test]
    public async Task Dragging_an_area_onto_the_Areas_link_moves_it_to_the_top_level()
    {
        using var context = new AppTestContext();
        var work = await context.Areas.CreateAsync("Work");
        var garden = await context.Areas.CreateAsync("Garden", work.Id);
        var layout = context.Render<MainLayout>();

        Row(layout, "Garden").DragStart();
        Row(layout, "Areas").DragEnter();
        await Assert.That(Row(layout, "Areas").ClassList.Contains("over")).IsTrue();
        Row(layout, "Areas").Drop();

        await Assert.That((await context.Areas.FindAsync(garden.Id))!.ParentId).IsNull();
    }

    [Test]
    public async Task An_area_is_not_offered_as_a_place_to_drop_itself_its_parent_or_its_sub_areas()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var garden = await context.Areas.CreateAsync("Garden", home.Id);
        await context.Areas.CreateAsync("Shed", garden.Id);
        var layout = context.Render<MainLayout>();

        Row(layout, "Garden").DragStart();
        foreach (var name in new[] { "Garden", "Home", "Shed" })
        {
            Row(layout, name).DragEnter();
            await Assert.That(Row(layout, name).ClassList.Contains("over")).IsFalse().Because(name);
        }
    }

    [Test]
    public async Task Dropping_an_area_onto_one_of_its_sub_areas_is_refused_with_a_toast()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var garden = await context.Areas.CreateAsync("Garden", home.Id);
        var layout = context.Render<MainLayout>();

        Row(layout, "Home").DragStart();
        Row(layout, "Garden").Drop();

        await Assert.That(layout.Find(".toast").TextContent).Contains("can't be moved into itself or one of its own sub-areas");
        await Assert.That((await context.Areas.FindAsync(home.Id))!.ParentId).IsNull();
        await Assert.That((await context.Areas.FindAsync(garden.Id))!.ParentId).IsEqualTo(home.Id);
    }

    [Test]
    public async Task Deleting_moves_the_area_and_its_sub_areas_to_the_trash_at_once_and_offers_undo()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Areas.CreateAsync("Garden", home.Id);
        await context.Areas.CreateAsync("Work");
        var layout = context.Render<MainLayout>();

        Choose(layout, "Home", "Delete");

        await Assert.That(layout.FindAll("[role=dialog]")).IsEmpty();
        await Assert.That((await context.Areas.GetTreeAsync()).Select(node => node.Area.Name)).IsEquivalentTo(["Work"]);
        await Assert.That(context.AreaStore.All.Count(area => area.DeletedAt is not null)).IsEqualTo(2);
        await Assert.That(layout.Find(".toast").TextContent).Contains("“Home” moved to the trash");
        await Assert.That(layout.FindAll(".sidebar .area-row").Select(row => row.TextContent.Trim())).IsEquivalentTo(["Areas", "Work"]);

        layout.Find(".toast-action").Click();

        await Assert.That(AreaService.Flatten(await context.Areas.GetTreeAsync()).Select(node => node.Area.Name)).IsEquivalentTo(["Home", "Garden", "Work"]);
        layout.WaitForState(() => layout.FindAll(".sidebar .area-row").Count == 4);
    }

    [Test]
    public async Task Deleting_the_open_area_goes_back_to_the_Areas_page()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var garden = await context.Areas.CreateAsync("Garden", home.Id);
        var layout = context.Render<MainLayout>();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo($"areas/{garden.Id}");

        Choose(layout, "Home", "Delete");

        await Assert.That(context.CurrentUri).EndsWith("/areas");
    }

    [Test]
    public async Task Deleting_another_area_leaves_the_open_page_alone()
    {
        using var context = new AppTestContext();
        await context.Areas.CreateAsync("Home");
        var work = await context.Areas.CreateAsync("Work");
        var layout = context.Render<MainLayout>();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo($"areas/{work.Id}");

        Choose(layout, "Home", "Delete");

        await Assert.That(context.CurrentUri).EndsWith($"/areas/{work.Id}");
    }

    [Test]
    public async Task Deleting_an_area_changed_elsewhere_says_so_and_deletes_nothing()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        var layout = context.Render<MainLayout>();
        context.AreaStore.ChangeElsewhere(home.Id);

        Choose(layout, "Home", "Delete");

        await Assert.That(layout.Find(".toast").TextContent).Contains("“Home” was changed somewhere else, so it wasn't deleted.");
        await Assert.That((await context.Areas.GetTreeAsync()).Single().Area.Name).IsEqualTo("Home");
    }

    [Test]
    public async Task Archiving_hides_the_area_and_offers_undo()
    {
        using var context = new AppTestContext();
        await context.Areas.CreateAsync("Home");
        var layout = context.Render<MainLayout>();

        Choose(layout, "Home", "Archive");

        await Assert.That(await context.Areas.GetTreeAsync()).IsEmpty();
        await Assert.That(layout.Find(".toast").TextContent).Contains("“Home” archived");

        layout.Find(".toast-action").Click();

        await Assert.That((await context.Areas.GetTreeAsync()).Single().Area.Name).IsEqualTo("Home");
    }

    [Test]
    public async Task The_Areas_page_has_the_same_menu_for_every_area_at_every_level()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Areas.CreateAsync("Garden", home.Id);
        var layout = context.Render<MainLayout>(parameters => parameters.Add(p => p.Body, AppTestContext.Page<AreasPage>()));

        var buttons = layout.FindAll(".area-list button[aria-haspopup]");
        await Assert.That(buttons.Select(button => button.GetAttribute("aria-label")!)).IsEquivalentTo(["Actions for Home", "Actions for Garden"]);

        buttons[1].Click();
        layout.FindAll("[role=menuitem]").Single(item => item.TextContent.Trim() == "Settings…").Click();

        await Assert.That(layout.Find("[role=dialog] h2").TextContent).IsEqualTo("Garden settings");
    }

    [Test]
    public async Task The_sub_areas_on_an_area_page_have_no_menus()
    {
        using var context = new AppTestContext();
        var home = await context.Areas.CreateAsync("Home");
        await context.Areas.CreateAsync("Garden", home.Id);

        var page = context.Render<PageView>(parameters => parameters.Add(p => p.AreaId, home.Id));

        await Assert.That(page.FindAll(".area-list button")).IsEmpty();
    }

    [Test]
    public async Task A_new_area_is_not_made_by_the_new_task_shortcut_while_its_dialog_is_open()
    {
        using var context = new AppTestContext();
        var layout = context.Render<MainLayout>();
        Row(layout, "Areas").QuerySelector("button")!.Click();

        layout.Find(".app").KeyDown(new KeyboardEventArgs { Key = "n", Code = "KeyN", CtrlKey = true });

        await Assert.That(layout.FindAll("[role=dialog]")).Count().IsEqualTo(1);
    }

    private static IElement Row(IRenderedComponent<MainLayout> layout, string name) =>
        layout.FindAll(".sidebar .area-row").Single(row => row.QuerySelector("a")!.TextContent.Trim() == name);

    /// <summary>Opens an area's ⋯ menu and chooses an item.</summary>
    private static void Choose(IRenderedComponent<MainLayout> layout, string area, string item)
    {
        Row(layout, area).QuerySelector("button[aria-haspopup]")!.Click();
        layout.FindAll("[role=menuitem]").Single(menuItem => menuItem.TextContent.Trim() == item).Click();
    }
}
