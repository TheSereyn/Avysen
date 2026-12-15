using Avysen.Core.Pages;
using Avysen.UI.Pages;
using Bunit;

namespace Avysen.UI.Tests.Pages;

public class NewPageTests
{
    private const string Typed = """{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"Sow the beans"}]}]}""";

    private static int TitleFocuses(AppTestContext context) =>
        context.JSInterop.Invocations.Count(invocation => invocation.Identifier.Contains("focus", StringComparison.OrdinalIgnoreCase) && invocation.Identifier is not ("focus" or "focusedRow"));

    [Test]
    public async Task A_page_with_no_title_shows_Untitled_in_its_heading_and_a_placeholder_in_its_empty_title_field()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("");

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        await Assert.That(screen.Find("h1").TextContent.Trim()).IsEqualTo("Untitled");
        await Assert.That(screen.Find("#page-title").GetAttribute("value")).IsEqualTo("");
        await Assert.That(screen.Find("#page-title").GetAttribute("placeholder")).IsEqualTo("Untitled");
    }

    [Test]
    public async Task A_page_just_made_from_the_tree_puts_the_cursor_in_its_title_once()
    {
        using var context = new AppTestContext();
        var screen = context.Render<PageView>();

        screen.Find("button[aria-label='New page']").Click();
        var made = (await context.Pages.GetTreeAsync()).Single().Page;
        screen.Render(parameters => parameters.Add(p => p.Id, made.Id));

        await Assert.That(TitleFocuses(context)).IsEqualTo(1);

        // Another render of the same page leaves the cursor where the user put it.
        screen.Render(parameters => parameters.Add(p => p.Id, made.Id));
        await Assert.That(TitleFocuses(context)).IsEqualTo(1);
    }

    [Test]
    public async Task A_page_opened_from_the_tree_does_not_take_the_cursor()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Garden");

        context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        await Assert.That(TitleFocuses(context)).IsEqualTo(0);
    }

    [Test]
    public async Task A_page_with_no_content_offers_each_template_with_a_line_saying_what_it_is_for()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("");

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        var section = screen.Find(".template-choices");
        await Assert.That(screen.Find("#" + section.GetAttribute("aria-labelledby")).TextContent.Trim()).IsEqualTo("Start writing, or start from a template");
        var choices = section.QuerySelectorAll("button").Select(button => (button.QuerySelector(".name")!.TextContent, button.QuerySelector(".description")!.TextContent)).ToList();
        await Assert.That(choices).IsEquivalentTo(DocumentTemplates.All.Select(template => (template.Name, template.Purpose)), TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(choices.Select(choice => choice.Item1)).IsEquivalentTo(["Note", "Reference", "Meeting", "Journal", "Decision"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_page_that_has_content_does_not_offer_templates()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Garden");
        await context.Pages.SaveContentAsync(await context.Pages.GetContentAsync(page), System.Text.Encoding.UTF8.GetBytes(Typed));

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        await Assert.That(screen.FindAll(".template-choices")).IsEmpty();
    }

    [Test]
    [MethodDataSource(typeof(DocumentTemplatesData), nameof(DocumentTemplatesData.Others))]
    public async Task Choosing_a_template_fills_the_page_and_records_it_and_the_choices_go(DocumentType type)
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var name = DocumentTemplates.All.Single(template => template.Type == type).Name;

        screen.FindAll(".template-choices button").Single(button => button.QuerySelector(".name")!.TextContent == name).Click();

        await Assert.That((await context.Pages.FindAsync(page.Id))!.DocumentType).IsEqualTo(type);
        await Assert.That((await context.Pages.GetContentAsync(page)).Json).IsEqualTo(DocumentSchema.Write(DocumentTemplates.For(type)!));
        await Assert.That(screen.FindAll(".template-choices")).IsEmpty();
        // The editor is made again with the new content, and the cursor goes into it.
        var mounts = context.Editor.Mounts.Invocations["mount"];
        await Assert.That(mounts.Count).IsEqualTo(2);
        var options = mounts.Last().Arguments[1]!;
        await Assert.That((string?)options.GetType().GetProperty("content")!.GetValue(options)).IsEqualTo(DocumentSchema.Write(DocumentTemplates.For(type)!));
        await Assert.That(context.Editor.Focuses).IsEqualTo(1);
    }

    [Test]
    public async Task Choosing_Note_keeps_the_page_blank_and_puts_the_cursor_in_it()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        screen.FindAll(".template-choices button").First().Click();

        await Assert.That(screen.FindAll(".template-choices")).IsEmpty();
        await Assert.That((await context.Pages.FindAsync(page.Id))!.DocumentType).IsEqualTo(DocumentType.Note);
        await Assert.That(context.PageStore.Links).IsEmpty();
        await Assert.That(context.Editor.Mounts.Invocations["mount"].Count).IsEqualTo(1);
        await Assert.That(context.Editor.Focuses).IsEqualTo(1);
    }

    [Test]
    public async Task Typing_in_the_page_dismisses_the_templates_for_good()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var editor = screen.FindComponent<DocumentEditor>();
        context.Editor.Contains(Typed);

        await editor.InvokeAsync(editor.Instance.Changed);

        await Assert.That(screen.FindAll(".template-choices")).IsEmpty();
    }

    [Test]
    public async Task A_template_chosen_while_the_title_left_for_it_is_saving_waits_for_it_and_both_are_kept()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var renaming = new TaskCompletionSource();
        context.PageStore.HoldPageUpdates = renaming.Task;

        // Clicking a template is what leaves the title, so its rename is still being saved when the template is chosen.
        screen.Find("#page-title").Change("Weekly sync");
        screen.FindAll(".template-choices button").Single(button => button.QuerySelector(".name")!.TextContent == "Meeting").Click();
        context.PageStore.HoldPageUpdates = null;
        renaming.SetResult();

        screen.WaitForState(() => screen.FindAll(".template-choices").Count == 0);
        var stored = (await context.Pages.FindAsync(page.Id))!;
        await Assert.That((stored.Title, stored.DocumentType)).IsEqualTo(("Weekly sync", DocumentType.Meeting));
        await Assert.That((await context.Pages.GetContentAsync(page)).Json).IsEqualTo(DocumentSchema.Write(DocumentTemplates.For(DocumentType.Meeting)!));
        await Assert.That(screen.FindAll("[role=alert]")).IsEmpty();
    }

    [Test]
    public async Task A_template_chosen_for_a_page_changed_elsewhere_says_so_and_changes_nothing()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        context.PageStore.ChangeElsewhere(page.Id);

        screen.FindAll(".template-choices button").Single(button => button.QuerySelector(".name")!.TextContent == "Meeting").Click();

        await Assert.That(screen.Find("[role=alert]").TextContent).Contains("changed somewhere else");
        await Assert.That((await context.Pages.FindAsync(page.Id))!.DocumentType).IsEqualTo(DocumentType.Note);
        await Assert.That(await context.PageStore.FindContentAsync(page.Id)).IsNull();
        await Assert.That(context.Editor.Focuses).IsEqualTo(0);
    }
}

public static class DocumentTemplatesData
{
    public static IEnumerable<DocumentType> Others() => DocumentTemplates.All.Select(template => template.Type).Where(type => type != DocumentType.Note);
}
