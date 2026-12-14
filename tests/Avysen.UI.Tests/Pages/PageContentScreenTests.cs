using Avysen.UI.Pages;
using Bunit;

namespace Avysen.UI.Tests.Pages;

public class PageContentScreenTests
{
    private const string Typed = """{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"Sow the beans"}]}]}""";

    [Test]
    public async Task Opens_the_stored_content_in_the_editor_and_says_it_is_saved()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        await context.Pages.SaveContentAsync(await context.Pages.GetContentAsync(page), System.Text.Encoding.UTF8.GetBytes(Typed));

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        var mount = context.Editor.Mounts.Invocations["mount"].Single();
        var options = mount.Arguments[1]!;
        var content = (string?)options.GetType().GetProperty("content")!.GetValue(options);
        await Assert.That(content!).Contains("Sow the beans");
        await Assert.That(options.GetType().GetProperty("label")!.GetValue(options)).IsEqualTo("Content");
        await Assert.That(screen.Find(".save-status").TextContent).IsEqualTo("Saved");
        await Assert.That(screen.Find(".save-status").GetAttribute("role")).IsEqualTo("status");
    }

    [Test]
    public async Task Typing_saves_the_content_with_its_links_a_second_after_it_stops()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        var garden = await context.Pages.CreateAsync("Garden");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var editor = screen.FindComponent<DocumentEditor>();
        context.Editor.Contains($$$"""{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"Garden "},{"type":"recordLink","attrs":{"kind":"page","id":"{{{garden.Id}}}"}}]}]}""");

        await editor.InvokeAsync(editor.Instance.Changed);
        await Assert.That(screen.Find(".save-status").TextContent).IsEqualTo("Saving…");
        context.Time.Advance(DocumentEditor.SaveDelay);

        screen.WaitForState(() => screen.Find(".save-status").TextContent == "Saved");
        await Assert.That((await context.Pages.GetContentAsync(page)).Json).Contains("Garden");
        await Assert.That(context.PageStore.Links.Single().TargetId).IsEqualTo(garden.Id);
    }

    [Test]
    public async Task A_save_that_meets_a_newer_version_says_so_keeps_the_text_and_reloads_only_when_asked()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var editor = screen.FindComponent<DocumentEditor>();
        context.PageStore.ChangeContentElsewhere(page.Id, """{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"From elsewhere"}]}]}""");
        context.Editor.Contains(Typed);

        await editor.InvokeAsync(editor.Instance.Changed);
        await editor.InvokeAsync(editor.Instance.Blurred);

        await Assert.That(screen.Find("[role=alert]").TextContent).Contains("changed somewhere else since you opened it");
        await Assert.That(screen.Find(".save-status").TextContent).IsEqualTo("Not saved");
        await Assert.That((await context.Pages.GetContentAsync(page)).Json).Contains("From elsewhere");
        // Typing more saves nothing, so nothing can overwrite the other version.
        await editor.InvokeAsync(editor.Instance.Changed);
        await editor.InvokeAsync(editor.Instance.Blurred);
        await Assert.That(context.Editor.Reads).IsEqualTo(1);

        screen.FindAll("[role=alert] button").Single(button => button.TextContent.Trim() == "Reload").Click();

        await Assert.That(screen.FindAll("[role=alert]")).IsEmpty();
        await Assert.That(screen.Find(".save-status").TextContent).IsEqualTo("Saved");
        await Assert.That(context.Editor.Mounts.Invocations["mount"].Count).IsEqualTo(2);
    }

    [Test]
    public async Task A_save_that_fails_says_so_and_can_be_tried_again()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var editor = screen.FindComponent<DocumentEditor>();
        context.Editor.Contains(Typed);
        context.PageStore.FailNextContentSave = new IOException("The disk is full.");

        await editor.InvokeAsync(editor.Instance.Changed);
        await editor.InvokeAsync(editor.Instance.Blurred);

        await Assert.That(screen.Find("[role=alert]").TextContent).Contains("couldn't be saved");
        await Assert.That(screen.Find(".save-status").TextContent).IsEqualTo("Not saved");

        screen.FindAll("[role=alert] button").Single(button => button.TextContent.Trim() == "Try again").Click();

        screen.WaitForState(() => screen.Find(".save-status").TextContent == "Saved");
        await Assert.That(screen.FindAll("[role=alert]")).IsEmpty();
        await Assert.That((await context.Pages.GetContentAsync(page)).Json).Contains("Sow the beans");
    }

    [Test]
    public async Task A_document_the_schema_refuses_is_not_saved_and_says_so_until_a_change_mends_it()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var editor = screen.FindComponent<DocumentEditor>();
        context.Editor.Contains("""{"type":"doc","content":[{"type":"script"}]}""");

        await editor.InvokeAsync(editor.Instance.Changed);
        await editor.InvokeAsync(editor.Instance.Blurred);

        await Assert.That(screen.Find("[role=alert]").TextContent).Contains("Undoing the last change may fix it");
        await Assert.That((await context.Pages.GetContentAsync(page)).Revision).IsEqualTo(0);

        context.Editor.Contains("""{"type":"doc","content":[{"type":"paragraph"}]}""");
        await editor.InvokeAsync(editor.Instance.Changed);
        await editor.InvokeAsync(editor.Instance.Blurred);

        await Assert.That(screen.FindAll("[role=alert]")).IsEmpty();
        await Assert.That((await context.Pages.GetContentAsync(page)).Revision).IsEqualTo(1);
    }

    [Test]
    public async Task Stored_content_that_cant_be_read_is_not_opened_so_it_cant_be_saved_over()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        context.PageStore.ChangeContentElsewhere(page.Id, """{"type":"doc","type":"doc","content":[{"type":"paragraph"}]}""");

        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));

        await Assert.That(screen.Find("[role=alert]").TextContent).Contains("can't be opened");
        await Assert.That(screen.FindComponents<DocumentEditor>()).IsEmpty();
        await Assert.That(screen.FindAll(".save-status")).IsEmpty();
    }

    [Test]
    public async Task Leaving_the_page_saves_what_was_typed()
    {
        using var context = new AppTestContext();
        var page = await context.Pages.CreateAsync("Notes");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, page.Id));
        var editor = screen.FindComponent<DocumentEditor>();
        context.Editor.Contains(Typed);
        await editor.InvokeAsync(editor.Instance.Changed);

        await context.DisposeComponentsAsync();

        await Assert.That((await context.Pages.GetContentAsync(page)).Json).Contains("Sow the beans");
    }

    [Test]
    public async Task Going_to_another_page_saves_the_first_into_its_own_content()
    {
        using var context = new AppTestContext();
        var first = await context.Pages.CreateAsync("First");
        var second = await context.Pages.CreateAsync("Second");
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, first.Id));
        var editor = screen.FindComponent<DocumentEditor>();
        context.Editor.Contains(Typed);
        await editor.InvokeAsync(editor.Instance.Changed);

        screen.Render(parameters => parameters.Add(p => p.Id, second.Id));

        screen.WaitForState(() => context.PageStore.FindContentAsync(first.Id).Result is not null);
        await Assert.That((await context.Pages.GetContentAsync(first)).Json).Contains("Sow the beans");
        await Assert.That((await context.Pages.GetContentAsync(second)).Revision).IsEqualTo(0);
    }

    private const string Alpha = """{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"Alpha text"}]}]}""";
    private const string Beta = """{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"Beta text"}]}]}""";

    private static string? ShownContent(AppTestContext context)
    {
        var options = context.Editor.Mounts.Invocations["mount"].Last().Arguments[1]!;
        return (string?)options.GetType().GetProperty("content")!.GetValue(options);
    }

    [Test]
    public async Task A_page_whose_content_arrives_after_the_next_page_was_opened_is_not_shown_under_it()
    {
        using var context = new AppTestContext();
        var first = await context.Pages.CreateAsync("First");
        var second = await context.Pages.CreateAsync("Second");
        await context.Pages.SaveContentAsync(await context.Pages.GetContentAsync(first), System.Text.Encoding.UTF8.GetBytes(Alpha));
        await context.Pages.SaveContentAsync(await context.Pages.GetContentAsync(second), System.Text.Encoding.UTF8.GetBytes(Beta));
        var release = context.PageStore.HoldContentReads(first.Id);
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, first.Id));

        screen.Render(parameters => parameters.Add(p => p.Id, second.Id));
        screen.WaitForState(() => screen.FindAll(".save-status").Count == 1);
        release();
        await screen.InvokeAsync(() => { });

        var editor = screen.FindComponent<DocumentEditor>();
        await Assert.That(ShownContent(context)).Contains("Beta text");
        await Assert.That(screen.Find("#page-title").GetAttribute("value")).IsEqualTo("Second");

        context.Editor.Contains(Typed);
        await editor.InvokeAsync(editor.Instance.Changed);
        await editor.InvokeAsync(editor.Instance.Blurred);

        await Assert.That((await context.Pages.GetContentAsync(second)).Json).Contains("Sow the beans");
        await Assert.That((await context.Pages.GetContentAsync(first)).Json).Contains("Alpha text");
    }

    [Test]
    public async Task What_was_typed_in_a_page_is_saved_into_it_when_the_next_page_is_opened_before_that_one_loads()
    {
        using var context = new AppTestContext();
        var first = await context.Pages.CreateAsync("First");
        var second = await context.Pages.CreateAsync("Second");
        await context.Pages.SaveContentAsync(await context.Pages.GetContentAsync(second), System.Text.Encoding.UTF8.GetBytes(Beta));
        var screen = context.Render<PageView>(parameters => parameters.Add(p => p.Id, first.Id));
        var editor = screen.FindComponent<DocumentEditor>();
        context.Editor.Contains(Typed);
        await editor.InvokeAsync(editor.Instance.Changed);
        var release = context.PageStore.HoldContentReads(second.Id);

        screen.Render(parameters => parameters.Add(p => p.Id, second.Id));

        // The page left has its text stored while the next one is still loading, and the next is not drawn with it.
        screen.WaitForState(() => context.PageStore.FindContentAsync(first.Id).Result is not null);
        await Assert.That((await context.Pages.GetContentAsync(first)).Json).Contains("Sow the beans");
        await Assert.That(screen.FindComponents<DocumentEditor>()).IsEmpty();

        release();
        screen.WaitForState(() => screen.FindComponents<DocumentEditor>().Count == 1);

        await Assert.That(ShownContent(context)).Contains("Beta text");
        await Assert.That((await context.Pages.GetContentAsync(second)).Revision).IsEqualTo(1);
    }
}
