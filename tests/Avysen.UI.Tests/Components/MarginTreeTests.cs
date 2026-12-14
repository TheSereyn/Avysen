using Avysen.UI.Components;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using TUnit.Assertions.Enums;

namespace Avysen.UI.Tests.Components;

public class MarginTreeTests
{
    private static readonly Guid _home = Id(1);
    private static readonly Guid _garden = Id(2);
    private static readonly Guid _shed = Id(3);
    private static readonly Guid _kitchen = Id(4);
    private static readonly Guid _work = Id(5);

    // Home
    //   Garden
    //     Shed
    //   Kitchen
    // Work
    private static readonly MarginTreeItem[] _items =
    [
        new(_home, null, "Home"),
        new(_garden, _home, "Garden"),
        new(_shed, _garden, "Shed"),
        new(_kitchen, _home, "Kitchen"),
        new(_work, null, "Work"),
    ];

    [Test]
    public async Task Rows_read_down_the_tree_with_their_level_and_place_among_their_siblings()
    {
        using var context = new AppTestContext();

        var tree = RenderTree(context);

        await Assert.That(Titles(tree)).IsEquivalentTo(["Home", "Garden", "Shed", "Kitchen", "Work"], CollectionOrdering.Matching);
        await Assert.That(tree.Find("ul").GetAttribute("role")).IsEqualTo("tree");
        await Assert.That(tree.Find("ul").GetAttribute("aria-label")).IsEqualTo("Pages");
        await Assert.That(Row(tree, _shed).GetAttribute("aria-level")).IsEqualTo("3");
        await Assert.That(Row(tree, _kitchen).GetAttribute("aria-posinset")).IsEqualTo("2");
        await Assert.That(Row(tree, _kitchen).GetAttribute("aria-setsize")).IsEqualTo("2");
        await Assert.That(Row(tree, _home).GetAttribute("aria-expanded")).IsEqualTo("true");
        await Assert.That(Row(tree, _shed).HasAttribute("aria-expanded")).IsFalse();
        await Assert.That(Row(tree, _shed).QuerySelectorAll(".indent").Length).IsEqualTo(2);
    }

    [Test]
    public async Task Every_list_item_in_the_tree_has_the_role_none_so_that_only_items_are_in_it()
    {
        using var context = new AppTestContext();

        var tree = RenderTree(context);

        // The spacers that stand in for rows not drawn are given the role by the list's script, so a browser test covers them.
        var items = tree.FindAll("[role=tree] li.item");
        await Assert.That(items.Count).IsEqualTo(_items.Length);
        await Assert.That(items.All(item => item.GetAttribute("role") == "none")).IsTrue();
    }

    [Test]
    public async Task A_row_has_the_items_title_as_its_name_and_tooltip_and_its_state()
    {
        using var context = new AppTestContext();
        MarginTreeItem[] items = [new(_home, null, "A very long title that will not fit in the margin", IconName.FileText, Muted: true, Italic: true)];

        var tree = RenderTree(context, items);

        var row = Row(tree, _home);
        await Assert.That(row.GetAttribute("aria-label")).IsEqualTo("A very long title that will not fit in the margin");
        await Assert.That(row.QuerySelector(".title")!.GetAttribute("title")).IsEqualTo("A very long title that will not fit in the margin");
        await Assert.That(row.QuerySelector(".title")!.ClassList).Contains("muted");
        await Assert.That(row.QuerySelector(".title")!.ClassList).Contains("italic");
        await Assert.That(row.QuerySelectorAll(".item-icon svg").Length).IsEqualTo(1);
    }

    [Test]
    public async Task An_item_without_state_is_plain()
    {
        using var context = new AppTestContext();

        var tree = RenderTree(context);

        var title = Row(tree, _home).QuerySelector(".title")!;
        await Assert.That(title.ClassList).DoesNotContain("muted");
        await Assert.That(title.ClassList).DoesNotContain("italic");
        await Assert.That(tree.FindAll(".item-icon")).IsEmpty();
        await Assert.That(tree.FindAll(".actions")).IsEmpty();
    }

    [Test]
    public async Task Each_row_has_the_actions_it_is_given()
    {
        using var context = new AppTestContext();

        var tree = context.Render<MarginTree>(parameters => parameters
            .Add(p => p.TreeId, "pages").Add(p => p.Label, "Pages").Add(p => p.Items, _items)
            .Add(p => p.Actions, item => builder => builder.AddMarkupContent(0, $"<button type=\"button\">More for {item.Title}</button>")));

        await Assert.That(Row(tree, _shed).QuerySelector(".actions button")!.TextContent).IsEqualTo("More for Shed");
        await Assert.That(tree.FindAll(".actions button").Count).IsEqualTo(5);
    }

    [Test]
    public async Task An_item_with_no_parent_among_the_items_is_at_the_top_level()
    {
        using var context = new AppTestContext();
        MarginTreeItem[] items = [new(_home, null, "Home"), new(_shed, Id(99), "Shed")];

        var tree = RenderTree(context, items);

        await Assert.That(Titles(tree)).IsEquivalentTo(["Home", "Shed"], CollectionOrdering.Matching);
        await Assert.That(Row(tree, _shed).GetAttribute("aria-level")).IsEqualTo("1");
    }

    [Test]
    public async Task Clicking_a_row_opens_it()
    {
        using var context = new AppTestContext();
        Guid? opened = null;

        var tree = RenderTree(context, onOpen: id => opened = id);
        await tree.InvokeAsync(() => Row(tree, _kitchen).Click());

        await Assert.That(opened).IsEqualTo(_kitchen);
    }

    [Test]
    public async Task The_open_item_is_selected()
    {
        using var context = new AppTestContext();

        var tree = RenderTree(context, openId: _garden);

        await Assert.That(Row(tree, _garden).GetAttribute("aria-selected")).IsEqualTo("true");
        await Assert.That(Row(tree, _home).GetAttribute("aria-selected")).IsEqualTo("false");
    }

    // Collapsing

    [Test]
    public async Task Clicking_the_chevron_collapses_and_expands_without_opening()
    {
        using var context = new AppTestContext();
        Guid? opened = null;
        var tree = RenderTree(context, onOpen: id => opened = id);

        await tree.InvokeAsync(() => Row(tree, _home).QuerySelector(".twisty")!.Click());

        await Assert.That(Titles(tree)).IsEquivalentTo(["Home", "Work"], CollectionOrdering.Matching);
        await Assert.That(Row(tree, _home).GetAttribute("aria-expanded")).IsEqualTo("false");
        await Assert.That(opened).IsNull();

        await tree.InvokeAsync(() => Row(tree, _home).QuerySelector(".twisty")!.Click());

        await Assert.That(Titles(tree)).IsEquivalentTo(["Home", "Garden", "Shed", "Kitchen", "Work"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Which_items_are_collapsed_is_kept_for_the_tree_and_not_for_others()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context);
        await tree.InvokeAsync(() => Row(tree, _garden).QuerySelector(".twisty")!.Click());
        await tree.InvokeAsync(() => Row(tree, _home).QuerySelector(".twisty")!.Click());

        var again = RenderTree(context);
        var other = RenderTree(context, treeId: "areas");

        await Assert.That(Titles(again)).IsEquivalentTo(["Home", "Work"], CollectionOrdering.Matching);
        await Assert.That(Titles(other)).IsEquivalentTo(["Home", "Garden", "Shed", "Kitchen", "Work"], CollectionOrdering.Matching);
        await Assert.That(context.SettingsStore.Values.Keys).IsEquivalentTo(["tree.pages.collapsed"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Expanding_an_item_forgets_it_and_items_that_have_gone_are_forgotten()
    {
        using var context = new AppTestContext();
        context.SettingsStore.Values["tree.pages.collapsed"] = $"[\"{_garden}\",\"{Id(99)}\"]";
        var tree = RenderTree(context);
        await Assert.That(Titles(tree)).IsEquivalentTo(["Home", "Garden", "Kitchen", "Work"], CollectionOrdering.Matching);

        await tree.InvokeAsync(() => Row(tree, _home).QuerySelector(".twisty")!.Click());
        await tree.InvokeAsync(() => Row(tree, _home).QuerySelector(".twisty")!.Click());

        await Assert.That(context.SettingsStore.Values["tree.pages.collapsed"]).IsEqualTo($"[\"{_garden}\"]");
    }

    // Keyboard

    [Test]
    public async Task Only_one_row_is_a_tab_stop_which_is_the_open_one_or_else_the_first()
    {
        using var context = new AppTestContext();

        var first = RenderTree(context);
        var open = RenderTree(context, openId: _kitchen);

        await Assert.That(TabStops(first)).IsEquivalentTo([_home], CollectionOrdering.Matching);
        await Assert.That(TabStops(open)).IsEquivalentTo([_kitchen], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Down_and_up_move_between_rows_and_stop_at_the_ends()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context);

        await Press(tree, _home, "ArrowDown");
        await Assert.That(TabStops(tree)).IsEquivalentTo([_garden], CollectionOrdering.Matching);
        await Press(tree, _garden, "ArrowDown");
        await Assert.That(TabStops(tree)).IsEquivalentTo([_shed], CollectionOrdering.Matching);
        await Press(tree, _shed, "ArrowUp");
        await Assert.That(TabStops(tree)).IsEquivalentTo([_garden], CollectionOrdering.Matching);

        await Press(tree, _garden, "Home");
        await Press(tree, _home, "ArrowUp");
        await Assert.That(TabStops(tree)).IsEquivalentTo([_home], CollectionOrdering.Matching);
        await Press(tree, _home, "End");
        await Assert.That(TabStops(tree)).IsEquivalentTo([_work], CollectionOrdering.Matching);
        await Press(tree, _work, "ArrowDown");
        await Assert.That(TabStops(tree)).IsEquivalentTo([_work], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Moving_asks_the_script_to_focus_the_row_with_its_place_in_the_list()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context);

        await Press(tree, _home, "End");

        var focus = context.TreeModule.Invocations["focusRow"].Last();
        await Assert.That(focus.Arguments[1]).IsEqualTo(4);
        await Assert.That(focus.Arguments[2]).IsEqualTo(_work.ToString());
    }

    [Test]
    [Arguments(4, new[] { 1, 2, 3, 5 }, 5)]
    [Arguments(5, new[] { 1, 2, 3, 4 }, 4)]
    [Arguments(2, new[] { 1, 4, 5 }, 4)]
    [Arguments(1, new[] { 5 }, 5)]
    public async Task When_the_row_with_focus_goes_focus_moves_to_the_next_row_or_else_the_previous_one(int focused, int[] kept, int expected)
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context);
        context.FocusRow(Id(focused));
        var remaining = _items.Where(item => kept.Select(Id).Contains(item.Id)).ToList();

        tree.Render(parameters => parameters.Add(p => p.Items, remaining));

        var focus = context.TreeModule.Invocations["focusRow"].Last();
        await Assert.That(focus.Arguments[2]).IsEqualTo(Id(expected).ToString());
        await Assert.That(TabStops(tree)).IsEquivalentTo([Id(expected)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task When_a_row_without_focus_goes_nothing_is_focused()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context);

        tree.Render(parameters => parameters.Add(p => p.Items, _items.Where(item => item.Id != _kitchen).ToList()));

        await Assert.That(Calls(context.TreeModule, "focusRow")).IsEqualTo(0);
    }

    [Test]
    public async Task When_the_only_row_goes_there_is_nowhere_to_put_focus()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context, [new MarginTreeItem(_home, null, "Home")]);
        context.FocusRow(_home);

        tree.Render(parameters => parameters.Add(p => p.Items, new List<MarginTreeItem>()));

        await Assert.That(Calls(context.TreeModule, "focusRow")).IsEqualTo(0);
    }

    [Test]
    public async Task Right_expands_a_collapsed_item_then_moves_to_its_first_child()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context);
        await tree.InvokeAsync(() => Row(tree, _home).QuerySelector(".twisty")!.Click());
        await Assert.That(Titles(tree)).IsEquivalentTo(["Home", "Work"], CollectionOrdering.Matching);

        await Press(tree, _home, "ArrowRight");

        await Assert.That(Titles(tree)).IsEquivalentTo(["Home", "Garden", "Shed", "Kitchen", "Work"], CollectionOrdering.Matching);
        await Assert.That(TabStops(tree)).IsEquivalentTo([_home], CollectionOrdering.Matching);

        await Press(tree, _home, "ArrowRight");

        await Assert.That(TabStops(tree)).IsEquivalentTo([_garden], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Right_on_an_item_without_children_does_nothing()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context);

        await Press(tree, _shed, "ArrowRight");

        await Assert.That(TabStops(tree)).IsEquivalentTo([_home], CollectionOrdering.Matching);
        await Assert.That(Titles(tree).Count()).IsEqualTo(5);
    }

    [Test]
    public async Task Left_collapses_an_expanded_item_then_moves_to_its_parent()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context);

        await Press(tree, _garden, "ArrowLeft");

        await Assert.That(Titles(tree)).IsEquivalentTo(["Home", "Garden", "Kitchen", "Work"], CollectionOrdering.Matching);
        await Assert.That(TabStops(tree)).IsEquivalentTo([_garden], CollectionOrdering.Matching);

        await Press(tree, _garden, "ArrowLeft");

        await Assert.That(TabStops(tree)).IsEquivalentTo([_home], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Left_on_a_child_moves_to_the_parent_past_its_siblings_children()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context);

        await Press(tree, _kitchen, "ArrowLeft");

        await Assert.That(TabStops(tree)).IsEquivalentTo([_home], CollectionOrdering.Matching);
        await Assert.That(Titles(tree).Count()).IsEqualTo(5);
    }

    [Test]
    public async Task Left_at_the_top_level_with_nothing_to_collapse_does_nothing()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context);

        await Press(tree, _work, "ArrowLeft");

        await Assert.That(TabStops(tree)).IsEquivalentTo([_home], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Collapsing_with_the_keyboard_is_remembered()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context);

        await Press(tree, _home, "ArrowLeft");

        await Assert.That(Titles(RenderTree(context))).IsEquivalentTo(["Home", "Work"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Enter_opens_the_item()
    {
        using var context = new AppTestContext();
        Guid? opened = null;
        var tree = RenderTree(context, onOpen: id => opened = id);

        await Press(tree, _shed, "Enter");

        await Assert.That(opened).IsEqualTo(_shed);
    }

    [Test]
    [Arguments("ArrowDown")]
    [Arguments("Enter")]
    public async Task Keys_with_a_modifier_are_left_for_the_browser(string key)
    {
        using var context = new AppTestContext();
        Guid? opened = null;
        var tree = RenderTree(context, onOpen: id => opened = id);

        await tree.InvokeAsync(() => Row(tree, _home).KeyDown(new KeyboardEventArgs { Key = key, CtrlKey = true }));

        await Assert.That(opened).IsNull();
        await Assert.That(TabStops(tree)).IsEquivalentTo([_home], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Keys_and_clicks_in_an_action_are_not_the_rows()
    {
        using var context = new AppTestContext();
        Guid? opened = null;
        var pressed = 0;
        var clicked = 0;
        var tree = context.Render<MarginTree>(parameters => parameters
            .Add(p => p.TreeId, "pages").Add(p => p.Label, "Pages").Add(p => p.Items, _items)
            .Add(p => p.OnOpen, id => opened = id)
            .Add(p => p.Actions, item => builder =>
            {
                builder.OpenElement(0, "button");
                builder.AddAttribute(1, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, () => pressed++));
                builder.AddAttribute(2, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => clicked++));
                builder.CloseElement();
            }));

        await tree.InvokeAsync(() => Row(tree, _home).QuerySelector(".actions button")!.KeyDown(new KeyboardEventArgs { Key = "Enter" }));
        await tree.InvokeAsync(() => Row(tree, _home).QuerySelector(".actions button")!.Click());

        await Assert.That(pressed).IsEqualTo(1);
        await Assert.That(clicked).IsEqualTo(1);
        await Assert.That(opened).IsNull();
    }

    [Test]
    public async Task The_open_item_is_scrolled_into_view_when_it_changes_and_not_when_nothing_is_open()
    {
        using var context = new AppTestContext();
        var none = RenderTree(context);
        await Assert.That(context.TreeModule.Invocations.Count(call => call.Identifier == "revealRow")).IsEqualTo(0);

        var tree = RenderTree(context, openId: _kitchen);

        var reveal = context.TreeModule.Invocations["revealRow"].Single();
        await Assert.That(reveal.Arguments[1]).IsEqualTo(3);
        await Assert.That(reveal.Arguments[2]).IsEqualTo(_kitchen.ToString());

        tree.Render(parameters => parameters.Add(p => p.OpenId, _kitchen));
        await Assert.That(context.TreeModule.Invocations["revealRow"]).Count().IsEqualTo(1);

        tree.Render(parameters => parameters.Add(p => p.OpenId, _work));
        await Assert.That(context.TreeModule.Invocations["revealRow"].Last().Arguments[2]).IsEqualTo(_work.ToString());
    }

    // Markers on the line

    [Test]
    public async Task Nothing_is_marked_when_nothing_is_open()
    {
        using var context = new AppTestContext();

        var tree = RenderTree(context);

        await Assert.That(tree.FindAll(".dot")).IsEmpty();
    }

    [Test]
    public async Task The_open_item_has_a_large_dot_and_the_items_it_is_inside_have_small_ones()
    {
        using var context = new AppTestContext();

        var tree = RenderTree(context, openId: _shed);

        await Assert.That(Dots(tree, _shed)).IsEquivalentTo(["dot open"], CollectionOrdering.Matching);
        await Assert.That(Dots(tree, _garden)).IsEquivalentTo(["dot inside"], CollectionOrdering.Matching);
        await Assert.That(Dots(tree, _home)).IsEquivalentTo(["dot inside"], CollectionOrdering.Matching);
        await Assert.That(Dots(tree, _kitchen)).IsEmpty();
        await Assert.That(Dots(tree, _work)).IsEmpty();
    }

    [Test]
    public async Task An_open_top_level_item_is_marked_alone()
    {
        using var context = new AppTestContext();

        var tree = RenderTree(context, openId: _work);

        await Assert.That(tree.FindAll(".dot").Count).IsEqualTo(1);
        await Assert.That(Dots(tree, _work)).IsEquivalentTo(["dot open"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task The_markers_are_not_read_out()
    {
        using var context = new AppTestContext();

        var tree = RenderTree(context, openId: _shed);

        await Assert.That(tree.FindAll(".dot").All(dot => dot.GetAttribute("aria-hidden") == "true")).IsTrue();
    }

    [Test]
    public async Task An_open_item_inside_a_collapsed_one_has_its_dot_beneath_that_ones()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context, openId: _shed);

        await tree.InvokeAsync(() => Row(tree, _garden).QuerySelector(".twisty")!.Click());

        await Assert.That(Dots(tree, _garden)).IsEquivalentTo(["dot inside above", "dot open below"], CollectionOrdering.Matching);
        await Assert.That(Dots(tree, _home)).IsEquivalentTo(["dot inside"], CollectionOrdering.Matching);
        await Assert.That(tree.FindAll(".dot").Count).IsEqualTo(3);
    }

    [Test]
    public async Task With_several_collapsed_the_dots_stack_on_the_outermost_row_shown()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context, openId: _shed);
        await tree.InvokeAsync(() => Row(tree, _garden).QuerySelector(".twisty")!.Click());

        await tree.InvokeAsync(() => Row(tree, _home).QuerySelector(".twisty")!.Click());

        await Assert.That(Dots(tree, _home)).IsEquivalentTo(["dot inside above", "dot open below"], CollectionOrdering.Matching);
        await Assert.That(tree.FindAll(".dot").Count).IsEqualTo(2);
    }

    [Test]
    public async Task Expanding_again_gives_the_open_item_its_own_dot()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context, openId: _shed);
        await tree.InvokeAsync(() => Row(tree, _garden).QuerySelector(".twisty")!.Click());

        await tree.InvokeAsync(() => Row(tree, _garden).QuerySelector(".twisty")!.Click());

        await Assert.That(Dots(tree, _garden)).IsEquivalentTo(["dot inside"], CollectionOrdering.Matching);
        await Assert.That(Dots(tree, _shed)).IsEquivalentTo(["dot open"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task The_markers_follow_the_open_item_when_it_changes()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context, openId: _shed);

        tree.Render(parameters => parameters.Add(p => p.OpenId, _work));

        await Assert.That(Dots(tree, _shed)).IsEmpty();
        await Assert.That(Dots(tree, _garden)).IsEmpty();
        await Assert.That(Dots(tree, _work)).IsEquivalentTo(["dot open"], CollectionOrdering.Matching);
    }

    private static Guid Id(int number) => new($"00000000-0000-0000-0000-{number:D12}");

    [Test]
    public async Task Items_can_be_dragged_only_when_the_tree_is_told_what_to_do_with_a_drop()
    {
        using var context = new AppTestContext();

        var plain = RenderTree(context);
        var draggable = RenderTree(context, onMove: _ => { });

        await Assert.That(Row(plain, _home).HasAttribute("draggable")).IsFalse();
        await Assert.That(Row(draggable, _home).GetAttribute("draggable")).IsEqualTo("true");
    }

    [Test]
    public async Task An_item_dropped_on_another_is_moved_inside_it_and_the_row_beneath_the_pointer_shows_where()
    {
        using var context = new AppTestContext();
        var moves = new List<MarginTreeMove>();
        var tree = RenderTree(context, onMove: moves.Add);

        Row(tree, _work).DragStart();
        Row(tree, _kitchen).DragEnter();
        await Assert.That(Row(tree, _kitchen).ClassList).Contains("over");
        Row(tree, _kitchen).DragLeave();
        await Assert.That(Row(tree, _kitchen).ClassList).DoesNotContain("over");
        Row(tree, _kitchen).Drop();

        await Assert.That(moves).IsEquivalentTo([new MarginTreeMove(_work, _kitchen)]);
        await Assert.That(tree.FindAll(".over")).IsEmpty();
        await Assert.That(tree.Find(".margin-tree").ClassList).DoesNotContain("dragging");
    }

    [Test]
    public async Task Nothing_shows_where_an_item_would_go_onto_itself_the_item_it_is_in_or_one_inside_it()
    {
        using var context = new AppTestContext();
        var moves = new List<MarginTreeMove>();
        var tree = RenderTree(context, onMove: moves.Add);

        Row(tree, _garden).DragStart();
        Row(tree, _garden).DragEnter();
        Row(tree, _home).DragEnter();
        Row(tree, _shed).DragEnter();
        await Assert.That(tree.FindAll(".over")).IsEmpty();
        Row(tree, _garden).Drop();
        Row(tree, _garden).DragStart();
        Row(tree, _home).Drop();

        await Assert.That(moves).IsEmpty();
    }

    [Test]
    public async Task A_drop_on_an_item_inside_the_dragged_one_is_still_raised_so_the_receiver_can_refuse_it()
    {
        using var context = new AppTestContext();
        var moves = new List<MarginTreeMove>();
        var tree = RenderTree(context, onMove: moves.Add);

        Row(tree, _home).DragStart();
        Row(tree, _shed).Drop();

        await Assert.That(moves).IsEquivalentTo([new MarginTreeMove(_home, _shed)]);
    }

    [Test]
    public async Task The_top_level_line_shows_beneath_the_tree_only_while_an_item_inside_another_is_dragged()
    {
        using var context = new AppTestContext();
        var moves = new List<MarginTreeMove>();
        var tree = RenderTree(context, onMove: moves.Add);
        await Assert.That(tree.FindAll(".drop-top")).IsEmpty();

        Row(tree, _work).DragStart();
        await Assert.That(tree.FindAll(".drop-top")).IsEmpty();
        Row(tree, _work).DragEnd();
        Row(tree, _shed).DragStart();
        await Assert.That(tree.Find(".drop-top").TextContent.Trim()).IsEqualTo("Move to the top level");
        await Assert.That(tree.Find(".margin-tree").ClassList).Contains("dragging");
        tree.Find(".drop-top").DragEnter();
        await Assert.That(tree.Find(".drop-top").ClassList).Contains("over");
        tree.Find(".drop-top").Drop();

        await Assert.That(moves).IsEquivalentTo([new MarginTreeMove(_shed, null)]);
        await Assert.That(tree.FindAll(".drop-top")).IsEmpty();
    }

    [Test]
    public async Task Ending_a_drag_anywhere_clears_what_it_showed()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context, onMove: _ => { });
        Row(tree, _shed).DragStart();
        Row(tree, _work).DragEnter();

        Row(tree, _shed).DragEnd();

        await Assert.That(tree.FindAll(".over")).IsEmpty();
        await Assert.That(tree.FindAll(".drop-top")).IsEmpty();
    }

    [Test]
    public async Task A_tree_forced_open_shows_everything_whatever_was_collapsed_and_cannot_be_collapsed()
    {
        using var context = new AppTestContext();
        var tree = RenderTree(context);
        await tree.InvokeAsync(() => Row(tree, _home).QuerySelector(".twisty")!.Click());
        await Assert.That(Titles(tree)).IsEquivalentTo(["Home", "Work"], CollectionOrdering.Matching);

        tree.Render(parameters => parameters.Add(p => p.ForceExpanded, true));
        await Assert.That(Titles(tree)).IsEquivalentTo(["Home", "Garden", "Shed", "Kitchen", "Work"], CollectionOrdering.Matching);
        await tree.InvokeAsync(() => Row(tree, _home).QuerySelector(".twisty")!.Click());
        await Assert.That(Titles(tree)).IsEquivalentTo(["Home", "Garden", "Shed", "Kitchen", "Work"], CollectionOrdering.Matching);

        // What was collapsed before is as it was when the tree is no longer forced.
        tree.Render(parameters => parameters.Add(p => p.ForceExpanded, false));
        await Assert.That(Titles(tree)).IsEquivalentTo(["Home", "Work"], CollectionOrdering.Matching);
    }

    private static IRenderedComponent<MarginTree> RenderTree(AppTestContext context, IReadOnlyList<MarginTreeItem>? items = null,
        Guid? openId = null, Action<Guid>? onOpen = null, string treeId = "pages", Action<MarginTreeMove>? onMove = null) =>
        context.Render<MarginTree>(parameters =>
        {
            parameters
                .Add(p => p.TreeId, treeId).Add(p => p.Label, "Pages").Add(p => p.Items, items ?? _items).Add(p => p.OpenId, openId)
                .Add(p => p.OnOpen, onOpen ?? (_ => { }));
            if (onMove is not null)
            {
                parameters.Add(p => p.OnMove, onMove);
            }
        });

    private static AngleSharp.Dom.IElement Row(IRenderedComponent<MarginTree> tree, Guid id) =>
        tree.Find($"[role=treeitem][data-id='{id}']");

    private static IEnumerable<string> Titles(IRenderedComponent<MarginTree> tree) =>
        tree.FindAll("[role=treeitem] .title").Select(title => title.TextContent);

    private static IEnumerable<Guid> TabStops(IRenderedComponent<MarginTree> tree) =>
        tree.FindAll("[role=treeitem][tabindex='0']").Select(row => Guid.Parse(row.GetAttribute("data-id")!));

    /// <summary>The dots beside a row, from the top, by their classes.</summary>
    private static IEnumerable<string> Dots(IRenderedComponent<MarginTree> tree, Guid id) =>
        Row(tree, id).ParentElement!.QuerySelectorAll(".dot").Select(dot => string.Join(' ', dot.ClassList));

    private static Task Press(IRenderedComponent<MarginTree> tree, Guid id, string key) =>
        tree.InvokeAsync(() => Row(tree, id).KeyDown(new KeyboardEventArgs { Key = key }));

    private static int Calls(BunitJSModuleInterop module, string identifier) =>
        module.Invocations.ToArray().Count(call => call.Identifier == identifier);
}
