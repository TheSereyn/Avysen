using Avysen.Core.Tasks;
using Avysen.UI.Components;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace Avysen.UI.Tests.Components;

public class ControlTests
{
    [Test]
    public async Task A_field_labels_the_control_inside_it()
    {
        using var context = new BunitContext();

        var field = RenderField(context, hint: null, error: null);

        await Assert.That(field.Find("label").TextContent).IsEqualTo("Link");
        await Assert.That(field.Find("label").GetAttribute("for")).IsEqualTo(field.Find("input").Id);
        await Assert.That(field.Find("input").HasAttribute("aria-describedby")).IsFalse();
        await Assert.That(field.Find("input").HasAttribute("aria-invalid")).IsFalse();
    }

    [Test]
    public async Task A_field_describes_its_control_with_its_hint_and_error()
    {
        using var context = new BunitContext();

        var field = RenderField(context, hint: "Optional.", error: "Enter a web address.");

        var described = field.Find("input").GetAttribute("aria-describedby")!.Split(' ').Select(id => field.Find("#" + id).TextContent);
        await Assert.That(described).IsEquivalentTo(["Optional.", "Enter a web address."], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(field.Find("input").GetAttribute("aria-invalid")).IsEqualTo("true");
        await Assert.That(field.Find("[role=alert]").TextContent).IsEqualTo("Enter a web address.");
    }

    [Test]
    public async Task A_field_can_name_its_controls_id()
    {
        using var context = new BunitContext();

        var field = context.Render<Field>(parameters => parameters.Add(p => p.Label, "Title").Add(p => p.For, "task-title")
            .AddChildContent<TextInput>(input => input.Add(p => p.Value, "")));

        await Assert.That(field.Find("input").Id).IsEqualTo("task-title");
        await Assert.That(field.Find("label").GetAttribute("for")).IsEqualTo("task-title");
    }

    [Test]
    public async Task A_control_keeps_the_attributes_passed_to_it()
    {
        using var context = new BunitContext();

        var input = context.Render<TextInput>(parameters => parameters.Add(p => p.Value, "").AddUnmatched("id", "name").AddUnmatched("maxlength", 200).AddUnmatched("type", "url")).Find("input");

        await Assert.That(input.Id).IsEqualTo("name");
        await Assert.That(input.GetAttribute("maxlength")).IsEqualTo("200");
        await Assert.That(input.GetAttribute("type")).IsEqualTo("url");
    }

    [Test]
    public async Task Text_reads_and_changes_its_value()
    {
        using var context = new BunitContext();

        await Assert.That(Change<TextInput, string>(context, "Before", "After", "input")).IsEqualTo("After");
        await Assert.That(Change<TextArea, string>(context, "Before", "After", "textarea")).IsEqualTo("After");
    }

    [Test]
    public async Task Dates_times_and_numbers_read_and_change_their_value()
    {
        using var context = new BunitContext();

        await Assert.That(Change<DateInput, DateOnly?>(context, new DateOnly(2026, 7, 1), "2026-08-14", "input")).IsEqualTo(new DateOnly(2026, 8, 14));
        // Blazor adds the seconds that browsers leave out of a time.
        await Assert.That(Change<TimeInput, TimeOnly?>(context, new TimeOnly(9, 0), "14:30:00", "input")).IsEqualTo(new TimeOnly(14, 30));
        await Assert.That(Change<NumberInput, int?>(context, 10, "12", "input")).IsEqualTo(12);
    }

    [Test]
    public async Task Clearing_a_date_time_or_number_leaves_no_value()
    {
        using var context = new BunitContext();

        await Assert.That(Change<DateInput, DateOnly?>(context, new DateOnly(2026, 7, 1), "", "input")).IsNull();
        await Assert.That(Change<TimeInput, TimeOnly?>(context, new TimeOnly(9, 0), "", "input")).IsNull();
        await Assert.That(Change<NumberInput, int?>(context, 10, "", "input")).IsNull();
    }

    [Test]
    public async Task A_select_shows_its_value_and_changes_it()
    {
        using var context = new BunitContext();
        var chosen = WorkTaskStatus.Waiting;

        var select = context.Render<Select<WorkTaskStatus>>(parameters => parameters
            .Add(p => p.Value, chosen)
            .Add(p => p.ValueChanged, value => chosen = value)
            .AddChildContent("<option value=\"ToDo\">To do</option><option value=\"Waiting\">Waiting</option>")).Find("select");

        await Assert.That(select.GetAttribute("value")).IsEqualTo("Waiting");
        select.Change("ToDo");
        await Assert.That(chosen).IsEqualTo(WorkTaskStatus.ToDo);
    }

    [Test]
    public async Task Quick_add_takes_a_title_and_adds_it()
    {
        using var context = new BunitContext();
        var title = "Ring";
        var added = new List<string>();

        var quickAdd = context.Render<QuickAdd>(parameters => parameters
            .Add(p => p.Label, "New task").Add(p => p.MaxLength, 50)
            .Add(p => p.Value, title).Add(p => p.ValueChanged, value => title = value)
            .Add(p => p.OnAdd, () => added.Add(title)));
        await Assert.That(quickAdd.Find("input").GetAttribute("value")).IsEqualTo("Ring");
        quickAdd.Find("input").Change("Call the bank");
        quickAdd.Find("form").Submit();

        await Assert.That(added).IsEquivalentTo(["Call the bank"]);
        await Assert.That(quickAdd.Find("label").GetAttribute("for")).IsEqualTo(quickAdd.Find("input").Id);
        await Assert.That(quickAdd.Find("label").TextContent).IsEqualTo("New task");
        await Assert.That(quickAdd.Find("input").GetAttribute("maxlength")).IsEqualTo("50");
        await Assert.That(quickAdd.Find("button").GetAttribute("type")).IsEqualTo("submit");
    }

    [Test]
    public async Task Shortcut_keys_puts_each_key_in_its_own_element()
    {
        using var context = new BunitContext();

        var keys = context.Render<ShortcutKeys>(parameters => parameters.Add(p => p.Keys, ["Ctrl", "Alt", "Space"]));

        await Assert.That(keys.FindAll("kbd").Select(key => key.TextContent)).IsEquivalentTo(["Ctrl", "Alt", "Space"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    private static IRenderedComponent<Field> RenderField(BunitContext context, string? hint, string? error) =>
        context.Render<Field>(parameters => parameters.Add(p => p.Label, "Link").Add(p => p.Hint, hint).Add(p => p.Error, error)
            .AddChildContent<TextInput>(input => input.Add(p => p.Value, "")));

    private static TValue Change<TControl, TValue>(BunitContext context, TValue before, string typed, string element)
        where TControl : ControlBase<TValue>
    {
        var value = before;
        var control = context.Render<TControl>(parameters => parameters.Add(p => p.Value, before).Add(p => p.ValueChanged, EventCallback.Factory.Create<TValue>(context, changed => value = changed)));
        control.Find(element).Change(typed);
        return value;
    }
}
