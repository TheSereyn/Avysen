using Avysen.Core.Settings;
using Avysen.UI.Components;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Avysen.UI.Tests.Components;

public class ResizableMarginTests
{
    [Test]
    public async Task A_page_without_the_option_has_a_fixed_margin_and_loads_no_script()
    {
        using var context = new AppTestContext();

        var page = context.Render<Page>(parameters => parameters.AddChildContent("<p>Content</p>"));

        await Assert.That(page.FindAll(".resizable")).IsEmpty();
        await Assert.That(page.FindAll("[role=separator]")).IsEmpty();
        await Assert.That(page.FindAll(".margin-panel")).IsEmpty();
        await Assert.That(page.FindAll(".drawer-toggle")).IsEmpty();
        await Assert.That(context.JSInterop.Invocations).IsEmpty();
    }

    [Test]
    public async Task A_resizable_margin_has_a_focusable_separator_with_its_range()
    {
        using var context = new AppTestContext();

        var page = RenderResizable(context);

        var separator = page.Find("[role=separator]");
        await Assert.That(page.Find(".page").ClassList).Contains("resizable");
        await Assert.That(separator.GetAttribute("aria-orientation")).IsEqualTo("vertical");
        await Assert.That(separator.GetAttribute("aria-valuenow")).IsEqualTo("270");
        await Assert.That(separator.GetAttribute("aria-valuemin")).IsEqualTo("200");
        await Assert.That(separator.GetAttribute("aria-valuemax")).IsEqualTo("420");
        await Assert.That(separator.GetAttribute("tabindex")).IsEqualTo("0");
        await Assert.That(separator.GetAttribute("aria-label")).IsEqualTo("Resize the margin");
    }

    [Test]
    public async Task The_script_is_given_the_width_to_start_from()
    {
        using var context = new AppTestContext();
        context.SettingsStore.Values["margin.pages.width"] = "310";

        var page = RenderResizable(context);

        await Assert.That(page.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("310");
        await Assert.That(context.SeparatorModule.Invocations["attach"].Single().Arguments[4]).IsEqualTo(310);
    }

    [Test]
    [Arguments("10", "200")]
    [Arguments("9000", "420")]
    [Arguments("\"wide\"", "270")]
    public async Task A_width_kept_outside_the_range_or_unreadable_is_brought_back_into_it(string stored, string shown)
    {
        using var context = new AppTestContext();
        context.SettingsStore.Values["margin.pages.width"] = stored;

        var page = RenderResizable(context);

        await Assert.That(page.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo(shown);
    }

    [Test]
    public async Task Right_widens_it_by_16_and_left_narrows_it_by_16()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);

        await Press(page, "ArrowRight");
        await Press(page, "ArrowRight");
        await Press(page, "ArrowLeft");

        await Assert.That(page.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("286");
        await Assert.That(context.SeparatorModule.Invocations["show"].Select(call => (int)call.Arguments[1]!)).IsEquivalentTo([286, 302, 286], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task It_stays_between_200_and_420()
    {
        using var context = new AppTestContext();
        context.SettingsStore.Values["margin.pages.width"] = "410";
        var page = RenderResizable(context);

        await Press(page, "ArrowRight");
        await Press(page, "ArrowRight");
        await Assert.That(page.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("420");

        for (var i = 0; i < 20; i++)
        {
            await Press(page, "ArrowLeft");
        }

        await Assert.That(page.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("200");
    }

    [Test]
    public async Task Other_keys_and_keys_with_a_modifier_do_nothing()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);

        await Press(page, "ArrowUp");
        await page.InvokeAsync(() => page.Find("[role=separator]").KeyDown(new KeyboardEventArgs { Key = "ArrowRight", AltKey = true }));

        await Assert.That(page.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("270");
    }

    [Test]
    public async Task A_double_click_puts_it_back()
    {
        using var context = new AppTestContext();
        context.SettingsStore.Values["margin.pages.width"] = "390";
        var page = RenderResizable(context);

        await page.InvokeAsync(() => page.Find("[role=separator]").DoubleClick());

        await Assert.That(page.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("270");
    }

    [Test]
    public async Task The_width_a_drag_ends_at_is_taken_and_kept_in_range()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);

        await page.InvokeAsync(() => page.FindComponent<MarginSeparator>().Instance.Dragged(333));
        await Assert.That(page.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("333");

        await page.InvokeAsync(() => page.FindComponent<MarginSeparator>().Instance.Dragged(5000));
        await Assert.That(page.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("420");
    }

    [Test]
    public async Task The_width_is_kept_in_settings_once_changes_have_stopped()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);

        await Press(page, "ArrowRight");
        await Press(page, "ArrowRight");
        context.Time.Advance(TimeSpan.FromMilliseconds(100));
        await Press(page, "ArrowRight");
        context.Time.Advance(TimeSpan.FromMilliseconds(250));

        await Assert.That(context.SettingsStore.Values.ContainsKey("margin.pages.width")).IsFalse();

        context.Time.Advance(TimeSpan.FromMilliseconds(100));

        page.WaitForState(() => context.SettingsStore.Values.ContainsKey("margin.pages.width"));
        await Assert.That(context.SettingsStore.Values["margin.pages.width"]).IsEqualTo("318");
    }

    [Test]
    public async Task A_save_still_waiting_is_something_the_app_can_wait_for_before_it_stops()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);
        await Press(page, "ArrowRight");
        var pending = context.Services.GetRequiredService<PendingSaves>();

        var waiting = pending.WaitAsync();

        await Assert.That(waiting.IsCompleted).IsFalse();
        await Assert.That(context.SettingsStore.Values.ContainsKey("margin.pages.width")).IsFalse();

        context.Time.Advance(TimeSpan.FromMilliseconds(300));
        await waiting;

        await Assert.That(context.SettingsStore.Values["margin.pages.width"]).IsEqualTo("286");
    }

    [Test]
    public async Task A_change_made_just_before_leaving_the_screen_is_kept_and_a_return_restores_it()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);
        await Press(page, "ArrowLeft");

        await context.DisposeComponentsAsync();

        await Assert.That(context.SettingsStore.Values["margin.pages.width"]).IsEqualTo("254");
        await Assert.That(RenderResizable(context).Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("254");
    }

    [Test]
    public async Task Each_screen_keeps_its_own_width()
    {
        using var context = new AppTestContext();
        context.SettingsStore.Values["margin.pages.width"] = "300";
        context.SettingsStore.Values["margin.areas.width"] = "400";

        var pages = RenderResizable(context, "pages");
        var areas = RenderResizable(context, "areas");

        await Assert.That(pages.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("300");
        await Assert.That(areas.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("400");
    }

    [Test]
    public async Task Moving_to_another_screen_shows_its_width_and_the_next_change_saves_under_it()
    {
        using var context = new AppTestContext();
        context.SettingsStore.Values["margin.pages.width"] = "300";
        context.SettingsStore.Values["margin.area.width"] = "400";
        var page = RenderResizable(context, "pages");

        page.Render(parameters => parameters.Add(p => p.MarginId, "area"));

        await Assert.That(page.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("400");
        await Assert.That(context.SeparatorModule.Invocations["show"].Last().Arguments[1]).IsEqualTo(400);

        await Press(page, "ArrowRight");
        context.Time.Advance(TimeSpan.FromMilliseconds(300));
        page.WaitForState(() => context.SettingsStore.Values["margin.area.width"] == "416");

        await Assert.That(context.SettingsStore.Values["margin.pages.width"]).IsEqualTo("300");

        page.Render(parameters => parameters.Add(p => p.MarginId, "pages"));

        await Assert.That(page.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("300");
    }

    [Test]
    public async Task A_change_waiting_to_be_saved_when_the_screen_changes_is_saved_for_the_screen_it_was_made_on()
    {
        using var context = new AppTestContext();
        context.SettingsStore.Values["margin.pages.width"] = "300";
        context.SettingsStore.Values["margin.area.width"] = "400";
        var page = RenderResizable(context, "pages");
        await Press(page, "ArrowLeft");
        await Assert.That(context.SettingsStore.Values["margin.pages.width"]).IsEqualTo("300");

        page.Render(parameters => parameters.Add(p => p.MarginId, "area"));
        await context.Services.GetRequiredService<PendingSaves>().WaitAsync();
        context.Time.Advance(TimeSpan.FromMilliseconds(500));

        await Assert.That(context.SettingsStore.Values["margin.pages.width"]).IsEqualTo("284");
        await Assert.That(context.SettingsStore.Values["margin.area.width"]).IsEqualTo("400");
        await Assert.That(page.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("400");

        // Nothing to save on the way back, since the width was only looked at.
        page.Render(parameters => parameters.Add(p => p.MarginId, "pages"));
        await Assert.That(page.Find("[role=separator]").GetAttribute("aria-valuenow")).IsEqualTo("284");
        await Assert.That(context.SettingsStore.Values["margin.area.width"]).IsEqualTo("400");
    }

    // The drawer

    [Test]
    public async Task The_navigation_is_in_the_margin_beside_a_button_that_opens_it_as_a_drawer()
    {
        using var context = new AppTestContext();

        var page = RenderResizable(context);

        await Assert.That(page.Find(".margin-panel .margin-scroll").TextContent).IsEqualTo("The tree");
        var toggle = page.Find(".drawer-toggle button");
        await Assert.That(toggle.TextContent.Trim()).IsEqualTo("Pages");
        await Assert.That(toggle.GetAttribute("aria-expanded")).IsEqualTo("false");
        await Assert.That(toggle.GetAttribute("aria-controls")).IsEqualTo(page.Find(".margin-panel").Id);
        await Assert.That(page.FindAll(".scrim")).IsEmpty();
    }

    [Test]
    public async Task The_button_opens_the_drawer_with_a_scrim_and_moves_focus_into_it()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);

        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());

        await Assert.That(page.Find(".page").ClassList).Contains("drawer-open");
        await Assert.That(page.Find(".drawer-toggle button").GetAttribute("aria-expanded")).IsEqualTo("true");
        await Assert.That(page.FindAll(".scrim").Count).IsEqualTo(1);
        await Assert.That(context.JSInterop.Invocations["focusFirst"]).Count().IsEqualTo(1);
    }

    [Test]
    public async Task An_open_drawer_is_a_modal_dialog_named_for_its_button_and_a_closed_one_is_not()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);
        await Assert.That(page.Find(".margin-panel").HasAttribute("role")).IsFalse();
        await Assert.That(page.Find(".margin-panel").HasAttribute("aria-modal")).IsFalse();

        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());

        var panel = page.Find(".margin-panel");
        await Assert.That(panel.GetAttribute("role")).IsEqualTo("dialog");
        await Assert.That(panel.GetAttribute("aria-modal")).IsEqualTo("true");
        await Assert.That(panel.GetAttribute("aria-label")).IsEqualTo("Pages");

        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());

        await Assert.That(page.Find(".margin-panel").HasAttribute("role")).IsFalse();
        await Assert.That(page.Find(".margin-panel").HasAttribute("aria-label")).IsFalse();
    }

    [Test]
    public async Task The_page_content_is_inert_while_the_drawer_is_open_and_the_script_makes_the_rest_inert_and_lets_go()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);
        await Assert.That(page.Find(".page-content").HasAttribute("inert")).IsFalse();

        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());

        await Assert.That(page.Find(".page-content").HasAttribute("inert")).IsTrue();
        await Assert.That(page.Find(".page-content p").TextContent).IsEqualTo("Content");
        await Assert.That(page.Find(".margin-panel").HasAttribute("inert")).IsFalse();
        await Assert.That(context.JSInterop.Invocations["makeModal"]).Count().IsEqualTo(1);
        await Assert.That(context.JSInterop.Invocations["release"]).IsEmpty();

        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());

        await Assert.That(page.Find(".page-content").HasAttribute("inert")).IsFalse();
        await Assert.That(context.JSInterop.Invocations["release"]).Count().IsEqualTo(1);
    }

    [Test]
    public async Task A_drawer_that_goes_while_it_is_open_lets_go_of_the_rest()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);
        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());

        await page.Instance.DisposeAsync();

        await Assert.That(context.JSInterop.Invocations["release"]).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Escape_used_by_something_in_the_drawer_leaves_it_open_for_that_key_only()
    {
        using var context = new AppTestContext();
        DrawerKeys? keys = null;
        var page = context.Render<Page>(parameters => parameters
            .Add(p => p.MarginId, "pages").Add(p => p.NavigationLabel, "Pages")
            .Add(p => p.Navigation, (RenderFragment)(builder =>
            {
                builder.OpenComponent<CascadingValueCapture>(0);
                builder.AddAttribute(1, nameof(CascadingValueCapture.OnKeys), (Action<DrawerKeys>)(found => keys = found));
                builder.CloseComponent();
            })));
        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());

        keys!.UseEscape();
        await page.InvokeAsync(() => page.Find(".margin-panel").KeyDown(new KeyboardEventArgs { Key = "Escape" }));

        await Assert.That(page.Find(".page").ClassList).Contains("drawer-open");

        await page.InvokeAsync(() => page.Find(".margin-panel").KeyDown(new KeyboardEventArgs { Key = "Escape" }));

        await Assert.That(page.Find(".page").ClassList).DoesNotContain("drawer-open");
    }

    private sealed class CascadingValueCapture : ComponentBase
    {
        [CascadingParameter]
        public DrawerKeys? Keys { get; set; }

        [Parameter]
        public Action<DrawerKeys>? OnKeys { get; set; }

        protected override void OnInitialized() => OnKeys?.Invoke(Keys!);
    }

    [Test]
    public async Task The_button_closes_it_again()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);
        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());

        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());

        await Assert.That(page.Find(".page").ClassList).DoesNotContain("drawer-open");
        await Assert.That(page.FindAll(".scrim")).IsEmpty();
    }

    [Test]
    public async Task Escape_closes_the_drawer()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);
        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());

        await page.InvokeAsync(() => page.Find(".margin-panel").KeyDown(new KeyboardEventArgs { Key = "Escape" }));

        await Assert.That(page.Find(".page").ClassList).DoesNotContain("drawer-open");
        await Assert.That(page.FindAll(".scrim")).IsEmpty();
    }

    [Test]
    public async Task Clicking_the_scrim_closes_the_drawer()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);
        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());

        await page.InvokeAsync(() => page.Find(".scrim").Click());

        await Assert.That(page.Find(".page").ClassList).DoesNotContain("drawer-open");
    }

    [Test]
    public async Task Going_somewhere_from_the_drawer_closes_it()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);
        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());

        await page.InvokeAsync(() => context.Services.GetRequiredService<NavigationManager>().NavigateTo("pages/1"));

        await Assert.That(page.Find(".page").ClassList).DoesNotContain("drawer-open");
    }

    [Test]
    public async Task Going_somewhere_from_the_drawer_puts_focus_on_its_button_unless_focus_has_moved_since_the_row_chosen_is_shut_away()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);
        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());

        await page.InvokeAsync(() => context.Services.GetRequiredService<NavigationManager>().NavigateTo("pages/1"));

        // Asked of the script, which gives the button focus only if it is nowhere, so that a new page keeps its title's.
        await Assert.That(context.JSInterop.Invocations["focusIfLost"]).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Leaving_drawer_mode_closes_the_drawer_so_it_does_not_open_again_by_itself()
    {
        using var context = new AppTestContext();
        var page = RenderResizable(context);
        await page.InvokeAsync(() => page.Find(".drawer-toggle button").Click());
        await Assert.That(context.JSInterop.Invocations["watchLayout"]).Count().IsEqualTo(1);

        await page.InvokeAsync(() => page.Instance.LeftDrawerMode());

        await Assert.That(page.Find(".page").ClassList).DoesNotContain("drawer-open");
        await Assert.That(page.FindAll(".scrim")).IsEmpty();
        await Assert.That(page.Find(".drawer-toggle button").GetAttribute("aria-expanded")).IsEqualTo("false");
    }

    [Test]
    public async Task The_separator_is_no_drag_so_the_windows_drag_strip_does_not_take_its_clicks()
    {
        using var context = new AppTestContext();

        var page = RenderResizable(context);

        await Assert.That(page.Find("[role=separator]").ClassList).Contains("no-drag");
    }

    [Test]
    public async Task Navigation_without_the_resizable_option_is_still_a_drawer_when_narrow()
    {
        using var context = new AppTestContext();

        var page = context.Render<Page>(parameters => parameters.Add(p => p.Navigation, "The tree"));

        await Assert.That(page.FindAll("[role=separator]")).IsEmpty();
        await Assert.That(page.FindAll(".margin-panel")).Count().IsEqualTo(1);
        await Assert.That(page.FindAll(".drawer-toggle")).Count().IsEqualTo(1);
    }

    private static IRenderedComponent<Page> RenderResizable(AppTestContext context, string screen = "pages") =>
        context.Render<Page>(parameters => parameters
            .Add(p => p.MarginId, screen).Add(p => p.NavigationLabel, "Pages").Add(p => p.Navigation, "The tree").AddChildContent("<p>Content</p>"));

    private static Task Press(IRenderedComponent<Page> page, string key) =>
        page.InvokeAsync(() => page.Find("[role=separator]").KeyDown(new KeyboardEventArgs { Key = key }));
}
