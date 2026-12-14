using Avysen.UI.Components;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace Avysen.UI.Tests.Components;

public class MenuTests
{
    private const string Script = "./_content/Avysen.UI/Components/Menu.razor.js";

    [Test]
    public async Task The_button_is_a_menu_button_that_starts_closed()
    {
        using var context = Context();

        var menu = Render(context, out _);

        var button = menu.Find("button");
        await Assert.That(button.GetAttribute("aria-label")).IsEqualTo("Actions for Weekly review");
        await Assert.That(button.GetAttribute("aria-haspopup")).IsEqualTo("menu");
        await Assert.That(button.GetAttribute("aria-expanded")).IsEqualTo("false");
        await Assert.That(button.HasAttribute("aria-controls")).IsFalse();
        await Assert.That(menu.FindAll("[role=menu]")).IsEmpty();
    }

    [Test]
    public async Task Clicking_the_button_opens_the_menu_on_its_first_item()
    {
        using var context = Context();
        var menu = Render(context, out _);

        menu.Find("button").Click();

        var button = menu.Find("button");
        var list = menu.Find("[role=menu]");
        await Assert.That(button.GetAttribute("aria-expanded")).IsEqualTo("true");
        await Assert.That(button.GetAttribute("aria-controls")).IsEqualTo(list.Id);
        await Assert.That(list.GetAttribute("aria-label")).IsEqualTo("Actions for Weekly review");
        await Assert.That(Current(menu)).IsEqualTo("Rename");
        await Assert.That(FocusCalls(context)).IsEqualTo(1);
        context.JSInterop.VerifyInvoke("place");
    }

    [Test]
    [Arguments("ArrowDown", "Rename")]
    [Arguments("ArrowUp", "Delete")]
    public async Task An_arrow_on_the_button_opens_the_menu_on_the_first_or_last_item(string key, string focused)
    {
        using var context = Context();
        var menu = Render(context, out _);

        menu.Find("button").KeyDown(new KeyboardEventArgs { Key = key });

        await Assert.That(menu.Find("button").GetAttribute("aria-expanded")).IsEqualTo("true");
        await Assert.That(Current(menu)).IsEqualTo(focused);
        await Assert.That(FocusCalls(context)).IsGreaterThanOrEqualTo(1);
    }

    [Test]
    public async Task Other_keys_on_the_button_leave_the_menu_closed()
    {
        using var context = Context();
        var menu = Render(context, out _);

        menu.Find("button").KeyDown(new KeyboardEventArgs { Key = "a" });
        menu.Find("button").KeyDown(new KeyboardEventArgs { Key = "ArrowDown", CtrlKey = true });

        await Assert.That(menu.FindAll("[role=menu]")).IsEmpty();
    }

    [Test]
    public async Task Items_are_menu_items_and_groups_are_separated()
    {
        using var context = Context();
        var menu = Render(context, out _);

        menu.Find("button").Click();

        await Assert.That(menu.FindAll("[role=menuitem]").Select(item => item.TextContent.Trim())).IsEquivalentTo(["Rename", "Duplicate", "Delete"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(menu.FindAll("[role=separator]")).Count().IsEqualTo(1);
        await Assert.That(menu.Find("[role=menu]").Children.Select(child => child.GetAttribute("role")!)).IsEquivalentTo(["menuitem", "menuitem", "separator", "menuitem"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(menu.FindAll("[role=menuitem] svg")).Count().IsEqualTo(3);
        await Assert.That(menu.FindAll("[role=menuitem] svg").All(icon => icon.GetAttribute("aria-hidden") == "true")).IsTrue();
    }

    [Test]
    public async Task Only_the_current_item_is_in_the_tab_order()
    {
        using var context = Context();
        var menu = Render(context, out _);
        menu.Find("button").Click();

        await Assert.That(TabIndexes(menu)).IsEquivalentTo(["0", "-1", "-1"], TUnit.Assertions.Enums.CollectionOrdering.Matching);

        Press(menu, "ArrowDown");

        await Assert.That(TabIndexes(menu)).IsEquivalentTo(["-1", "0", "-1"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Arrows_move_between_items_and_wrap()
    {
        using var context = Context();
        var menu = Render(context, out _);
        menu.Find("button").Click();

        var visited = new List<string>();
        foreach (var key in new[] { "ArrowDown", "ArrowDown", "ArrowDown", "ArrowUp" })
        {
            Press(menu, key);
            visited.Add(Current(menu));
        }

        await Assert.That(visited).IsEquivalentTo(["Duplicate", "Delete", "Rename", "Delete"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Home_and_End_go_to_the_first_and_last_items()
    {
        using var context = Context();
        var menu = Render(context, out _);
        menu.Find("button").Click();

        Press(menu, "End");
        var last = Current(menu);
        Press(menu, "Home");

        await Assert.That(last).IsEqualTo("Delete");
        await Assert.That(Current(menu)).IsEqualTo("Rename");
        await Assert.That(FocusCalls(context)).IsEqualTo(3);
    }

    [Test]
    [Arguments("Enter")]
    [Arguments(" ")]
    public async Task Enter_or_Space_chooses_the_current_item_and_closes_the_menu(string key)
    {
        using var context = Context();
        var menu = Render(context, out var chosen);
        menu.Find("button").Click();
        Press(menu, "ArrowDown");
        Press(menu, "End");

        var before = FocusCalls(context);
        Press(menu, key);

        await Assert.That(chosen).IsEquivalentTo(["Delete"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(menu.FindAll("[role=menu]")).IsEmpty();
        await Assert.That(menu.Find("button").GetAttribute("aria-expanded")).IsEqualTo("false");
        await Assert.That(FocusCalls(context)).IsEqualTo(before + 1);
    }

    [Test]
    public async Task Focus_is_back_on_the_button_before_the_items_action_runs()
    {
        using var context = Context();
        var focusCalls = -1;
        var menu = context.Render<Menu>(parameters => parameters.Add(p => p.Label, "Actions for Weekly review").Add(p => p.ChildContent, (RenderFragment)(builder =>
        {
            builder.OpenComponent<MenuItem>(0);
            builder.AddAttribute(1, nameof(MenuItem.OnSelect), EventCallback.Factory.Create(this, () => focusCalls = FocusCalls(context)));
            builder.AddAttribute(2, nameof(MenuItem.ChildContent), (RenderFragment)(content => content.AddContent(0, "Delete")));
            builder.CloseComponent();
        })));
        menu.Find("button").Click();
        var before = FocusCalls(context);

        Press(menu, "Enter");

        // One call: the button's, and none after the action, which can take focus elsewhere or take the button away.
        await Assert.That(focusCalls).IsEqualTo(before + 1);
        await Assert.That(FocusCalls(context)).IsEqualTo(before + 1);
    }

    [Test]
    public async Task Clicking_an_item_chooses_it_and_closes_the_menu()
    {
        using var context = Context();
        var menu = Render(context, out var chosen);
        menu.Find("button").Click();

        menu.FindAll("[role=menuitem]")[1].Click();

        await Assert.That(chosen).IsEquivalentTo(["Duplicate"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(menu.FindAll("[role=menu]")).IsEmpty();
    }

    [Test]
    public async Task A_disabled_item_can_be_reached_but_not_chosen()
    {
        using var context = Context();
        var menu = Render(context, out var chosen, disable: "Duplicate");
        menu.Find("button").Click();

        Press(menu, "ArrowDown");
        var reached = Current(menu);
        Press(menu, "Enter");
        menu.FindAll("[role=menuitem]")[1].Click();

        await Assert.That(menu.FindAll("[role=menuitem]")[1].GetAttribute("aria-disabled")).IsEqualTo("true");
        await Assert.That(reached).IsEqualTo("Duplicate");
        await Assert.That(chosen).IsEmpty();
        await Assert.That(menu.FindAll("[role=menu]")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task A_danger_item_is_marked()
    {
        using var context = Context();
        var menu = Render(context, out _);

        menu.Find("button").Click();

        await Assert.That(menu.FindAll("[role=menuitem].danger").Select(item => item.TextContent.Trim())).IsEquivalentTo(["Delete"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("Escape")]
    [Arguments("Tab")]
    public async Task Escape_or_Tab_closes_the_menu_and_returns_focus_to_the_button(string key)
    {
        using var context = Context();
        var menu = Render(context, out var chosen);
        menu.Find("button").Click();

        var before = FocusCalls(context);
        Press(menu, key);

        await Assert.That(menu.FindAll("[role=menu]")).IsEmpty();
        await Assert.That(menu.Find("button").GetAttribute("aria-expanded")).IsEqualTo("false");
        await Assert.That(FocusCalls(context)).IsEqualTo(before + 1);
        await Assert.That(chosen).IsEmpty();
    }

    [Test]
    public async Task Clicking_outside_the_menu_closes_it()
    {
        using var context = Context();
        var menu = Render(context, out var chosen);
        menu.Find("button").Click();

        menu.Find(".backdrop").Click();

        await Assert.That(menu.FindAll("[role=menu]")).IsEmpty();
        await Assert.That(chosen).IsEmpty();
    }

    [Test]
    public async Task Keys_in_the_menu_do_not_reach_what_is_behind_it()
    {
        using var context = Context();
        var behind = new List<string>();
        var menu = context.Render<Wrapper>(parameters => parameters.Add(p => p.OnKeyDown, key => behind.Add(key.Key)).Add(p => p.Menu, MenuFragment(new List<string>(), null)));
        menu.Find("button").Click();

        Press(menu, "Escape");

        await Assert.That(behind).IsEmpty();
    }

    [Test]
    public async Task The_icon_and_button_attributes_can_be_chosen()
    {
        using var context = Context();

        var menu = context.Render<Menu>(parameters => parameters.Add(p => p.Label, "More").Add(p => p.Icon, IconName.Settings).Add(p => p.Tooltip, "More")
            .AddUnmatched("class", "row-menu").AddUnmatched("aria-haspopup", "true"));

        await Assert.That(menu.Find("button").ClassList).Contains("row-menu");
        await Assert.That(menu.Find("button").GetAttribute("title")).IsEqualTo("More");
        await Assert.That(menu.Find("button").GetAttribute("aria-haspopup")).IsEqualTo("menu");
    }

    [Test]
    public async Task An_item_outside_a_menu_is_refused()
    {
        using var context = Context();

        await Assert.That(() => context.Render<MenuItem>(parameters => parameters.AddChildContent("Rename"))).Throws<InvalidOperationException>();
    }

    private static BunitContext Context()
    {
        var context = new BunitContext();
        context.JSInterop.SetupModule(Script).SetupVoid("place", _ => true).SetVoidResult();
        return context;
    }

    private static IRenderedComponent<Menu> Render(BunitContext context, out List<string> chosen, string? disable = null)
    {
        var list = new List<string>();
        chosen = list;
        return context.Render<Menu>(parameters => parameters.Add(p => p.Label, "Actions for Weekly review").Add(p => p.ChildContent, Items(list, disable)));
    }

    private static RenderFragment MenuFragment(List<string> chosen, string? disable) => builder =>
    {
        builder.OpenComponent<Menu>(0);
        builder.AddAttribute(1, nameof(Menu.Label), "Actions for Weekly review");
        builder.AddAttribute(2, nameof(Menu.ChildContent), Items(chosen, disable));
        builder.CloseComponent();
    };

    /// <summary>Rename, Duplicate, a divider, then Delete.</summary>
    private static RenderFragment Items(List<string> chosen, string? disable) => builder =>
    {
        Item(builder, "Rename", IconName.FileText, false);
        Item(builder, "Duplicate", IconName.Plus, false);
        builder.OpenComponent<MenuDivider>(0);
        builder.CloseComponent();
        Item(builder, "Delete", IconName.Trash, true);

        void Item(RenderTreeBuilder b, string label, IconName icon, bool danger)
        {
            b.OpenComponent<MenuItem>(0);
            b.AddAttribute(1, nameof(MenuItem.Icon), (IconName?)icon);
            b.AddAttribute(2, nameof(MenuItem.Danger), danger);
            b.AddAttribute(3, nameof(MenuItem.Disabled), label == disable);
            b.AddAttribute(4, nameof(MenuItem.OnSelect), EventCallback.Factory.Create(chosen, () => chosen.Add(label)));
            b.AddAttribute(5, nameof(MenuItem.ChildContent), (RenderFragment)(content => content.AddContent(0, label)));
            b.CloseComponent();
        }
    };

    private static void Press(IRenderedComponent<Menu> menu, string key) => menu.Find("[role=menu]").KeyDown(new KeyboardEventArgs { Key = key });

    private static void Press(IRenderedComponent<Wrapper> wrapper, string key) => wrapper.Find("[role=menu]").KeyDown(new KeyboardEventArgs { Key = key });

    private static IEnumerable<string> TabIndexes(IRenderedComponent<Menu> menu) => menu.FindAll("[role=menuitem]").Select(item => item.GetAttribute("tabindex")!);

    /// <summary>
    /// The item that has the focus: the one in the tab order, which is the one focused. bUnit doesn't say which element
    /// a focus call was for, so <see cref="FocusCalls"/> says that one was made.
    /// </summary>
    private static string Current(IRenderedComponent<Menu> menu) => menu.Find("[role=menuitem][tabindex='0']").TextContent.Trim();

    private static int FocusCalls(BunitContext context) =>
        context.JSInterop.Invocations["Blazor._internal.domWrapper.focus"].Count;

    /// <summary>A parent that listens for keys, as a dialog does.</summary>
    private sealed class Wrapper : ComponentBase
    {
        [Parameter]
        public Action<KeyboardEventArgs> OnKeyDown { get; set; } = _ => { };

        [Parameter]
        public RenderFragment? Menu { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "div");
            builder.AddAttribute(1, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, OnKeyDown));
            builder.AddContent(2, Menu);
            builder.CloseElement();
        }
    }
}
