using System.Text.Json;
using Avysen.Core.Pages;
using Avysen.UI.Pages;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.UI.Tests.Pages;

public class DocumentEditorTests
{
    [Test]
    public async Task Mounts_the_island_with_the_content_label_and_embeds_then_says_it_is_ready()
    {
        using var context = new EditorContext();
        const string content = """{"type":"doc","content":[]}""";
        var ready = false;

        context.Render<DocumentEditor>(parameters => parameters
            .Add(editor => editor.Label, "Meeting notes")
            .Add(editor => editor.Content, content)
            .Add(editor => editor.Embeds, new Dictionary<string, string> { ["taskRef"] = "task-embed" })
            .Add(editor => editor.OnReady, EventCallback.Factory.Create(this, () => ready = true)));

        var options = JsonSerializer.SerializeToElement(context.MountOptions);
        await Assert.That(options.GetProperty("label").GetString()).IsEqualTo("Meeting notes");
        await Assert.That(options.GetProperty("embeds").GetProperty("taskRef").GetString()).IsEqualTo("task-embed");
        await Assert.That(options.GetProperty("content").GetString()).IsEqualTo(content);
        await Assert.That(options.GetProperty("listener").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(ready).IsTrue();
    }

    [Test]
    public async Task Saves_a_second_after_the_last_change_and_says_where_saving_has_got_to()
    {
        using var context = new EditorContext();
        var editor = context.RenderSaving();

        await editor.InvokeAsync(editor.Instance.Changed);
        await Assert.That(context.Statuses).IsEquivalentTo([DocumentSaveStatus.Unsaved]);
        context.Time.Advance(TimeSpan.FromMilliseconds(900));
        await editor.InvokeAsync(editor.Instance.Changed);
        context.Time.Advance(TimeSpan.FromMilliseconds(900));
        await Assert.That(context.Saved).IsEmpty();

        context.Time.Advance(TimeSpan.FromMilliseconds(100));

        // The timer fires on another thread and saves through the renderer.
        editor.WaitForState(() => context.Saved.Count == 1);
        await Assert.That(context.Saved.Single()).IsEqualTo(EditorContext.Document);
        await Assert.That(context.Statuses).IsEquivalentTo([DocumentSaveStatus.Unsaved, DocumentSaveStatus.Saving, DocumentSaveStatus.Saved], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Saves_at_once_when_it_loses_focus_and_not_again_after()
    {
        using var context = new EditorContext();
        var editor = context.RenderSaving();
        await editor.InvokeAsync(editor.Instance.Changed);

        await editor.InvokeAsync(editor.Instance.Blurred);
        context.Time.Advance(TimeSpan.FromSeconds(5));
        await editor.InvokeAsync(editor.Instance.Blurred);

        await Assert.That(context.Saved.Count).IsEqualTo(1);
        await Assert.That(editor.Instance.Status).IsEqualTo(DocumentSaveStatus.Saved);
    }

    [Test]
    public async Task Does_nothing_on_blur_without_a_change()
    {
        using var context = new EditorContext();
        var editor = context.RenderSaving();

        await editor.InvokeAsync(editor.Instance.Blurred);

        await Assert.That(context.Saved).IsEmpty();
        await Assert.That(context.Editor.Reads).IsEqualTo(0);
    }

    [Test]
    public async Task A_change_made_during_a_save_is_saved_straight_after()
    {
        using var context = new EditorContext();
        var editor = context.RenderSaving();
        var first = true;
        context.Outcome = async () =>
        {
            if (first)
            {
                first = false;
                await editor.Instance.Changed();
            }

            return DocumentSaveResult.Saved;
        };
        await editor.InvokeAsync(editor.Instance.Changed);

        await editor.InvokeAsync(editor.Instance.Blurred);

        await Assert.That(context.Saved.Count).IsEqualTo(2);
        await Assert.That(editor.Instance.Status).IsEqualTo(DocumentSaveStatus.Saved);
    }

    [Test]
    public async Task A_failed_save_is_not_saved_and_is_tried_again_after_the_next_change()
    {
        using var context = new EditorContext();
        var editor = context.RenderSaving();
        context.Outcome = () => Task.FromResult(DocumentSaveResult.Failed);
        await editor.InvokeAsync(editor.Instance.Changed);
        await editor.InvokeAsync(editor.Instance.Blurred);
        await Assert.That(editor.Instance.Status).IsEqualTo(DocumentSaveStatus.NotSaved);

        context.Outcome = () => Task.FromResult(DocumentSaveResult.Saved);
        await editor.InvokeAsync(editor.Instance.SaveNowAsync);

        await Assert.That(context.Saved.Count).IsEqualTo(2);
        await Assert.That(editor.Instance.Status).IsEqualTo(DocumentSaveStatus.Saved);
    }

    [Test]
    public async Task After_a_stopped_save_it_saves_nothing_more_until_the_content_is_replaced()
    {
        using var context = new EditorContext();
        var editor = context.RenderSaving();
        context.Outcome = () => Task.FromResult(DocumentSaveResult.Stopped);
        await editor.InvokeAsync(editor.Instance.Changed);
        await editor.InvokeAsync(editor.Instance.Blurred);

        await editor.InvokeAsync(editor.Instance.Changed);
        context.Time.Advance(TimeSpan.FromSeconds(2));
        await editor.InvokeAsync(editor.Instance.Blurred);

        await Assert.That(context.Saved.Count).IsEqualTo(1);
        await Assert.That(editor.Instance.Status).IsEqualTo(DocumentSaveStatus.NotSaved);

        context.Outcome = () => Task.FromResult(DocumentSaveResult.Saved);
        await editor.InvokeAsync(() => editor.Instance.SetContentAsync(EditorContext.Document));
        await editor.InvokeAsync(editor.Instance.Changed);
        await editor.InvokeAsync(editor.Instance.Blurred);
        await Assert.That(context.Saved.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Saves_what_is_left_when_it_goes()
    {
        using var context = new EditorContext();
        var editor = context.RenderSaving();
        await editor.InvokeAsync(editor.Instance.Changed);

        await context.DisposeComponentsAsync();

        await Assert.That(context.Saved.Count).IsEqualTo(1);
    }

    [Test]
    public async Task A_document_too_large_to_save_is_never_read_and_says_so()
    {
        using var context = new EditorContext();
        var tooLarge = false;
        var editor = context.RenderSaving(parameters => parameters.Add(p => p.OnTooLarge, () => tooLarge = true));
        context.Editor.Contains(new byte[DocumentSchema.MaxBytes + 1]);
        await editor.InvokeAsync(editor.Instance.Changed);

        await editor.InvokeAsync(editor.Instance.Blurred);

        await Assert.That(tooLarge).IsTrue();
        await Assert.That(context.Saved).IsEmpty();
        await Assert.That(editor.Instance.Status).IsEqualTo(DocumentSaveStatus.NotSaved);
    }

    [Test]
    public async Task Saving_all_waits_for_an_island_still_mounting_and_then_saves_what_was_typed()
    {
        using var context = new EditorContext(holdMount: true);
        var editor = context.RenderSaving();
        await editor.InvokeAsync(editor.Instance.Changed);

        var saving = editor.Instance.SaveAllAsync();

        await Assert.That(saving.IsCompleted).IsFalse();
        await Assert.That(context.Saved).IsEmpty();

        context.Editor.FinishMounting();

        await Assert.That(await saving.WaitAsync(TimeSpan.FromSeconds(10))).IsTrue();
        await Assert.That(context.Saved.Single()).IsEqualTo(EditorContext.Document);
        await Assert.That(editor.Instance.Status).IsEqualTo(DocumentSaveStatus.Saved);
    }

    [Test]
    public async Task Losing_focus_before_the_island_has_mounted_saves_once_it_has()
    {
        using var context = new EditorContext(holdMount: true);
        var editor = context.RenderSaving();
        await editor.InvokeAsync(editor.Instance.Changed);

        var blurred = editor.Instance.Blurred();
        await Assert.That(blurred.IsCompleted).IsFalse();
        context.Editor.FinishMounting();
        await blurred.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(context.Saved.Count).IsEqualTo(1);
        await Assert.That(editor.Instance.Status).IsEqualTo(DocumentSaveStatus.Saved);
    }

    [Test]
    public async Task An_editor_that_goes_while_its_script_is_loading_mounts_nothing()
    {
        using var context = new EditorContext(holdImport: true);
        var told = 0;
        var editor = context.RenderSaving(parameters => parameters.Add(component => component.OnReady, () => told++)).Instance;

        await context.DisposeComponentsAsync();
        context.Editor.FinishMounting();

        // Mounting it would hand the island a listener that has been let go of, which ends the circuit.
        await Task.Delay(100);
        await Assert.That(context.Editor.Mounted).IsEqualTo(0);
        await Assert.That(editor.IsReady).IsFalse();
        await Assert.That(told).IsEqualTo(0);
    }

    [Test]
    public async Task An_editor_that_goes_while_it_is_mounting_takes_the_island_down_once_it_has()
    {
        using var context = new EditorContext(holdMount: true);
        var editor = context.RenderSaving().Instance;

        await context.DisposeComponentsAsync();
        context.Editor.FinishMounting();

        for (var waited = 0; context.Editor.Destroyed == 0 && waited < 100; waited++)
        {
            await Task.Delay(100);
        }

        await Assert.That(context.Editor.Destroyed).IsEqualTo(1);
        await Assert.That(context.Editor.Mounted).IsEqualTo(1);
        await Assert.That(editor.IsReady).IsFalse();
    }

    [Test]
    public async Task The_cursor_is_given_only_to_a_ready_editor_and_the_page_is_told_when_it_is()
    {
        using var context = new EditorContext(holdMount: true);
        var told = 0;
        var editor = context.RenderSaving(parameters => parameters.Add(component => component.OnReady, () => told++));

        await editor.Instance.FocusAsync();
        await Assert.That(editor.Instance.IsReady).IsFalse();
        await Assert.That(told).IsEqualTo(0);
        await Assert.That(context.Editor.Focuses).IsEqualTo(0);

        context.Editor.FinishMounting();
        editor.WaitForState(() => editor.Instance.IsReady);
        await editor.Instance.FocusAsync();

        await Assert.That(told).IsEqualTo(1);
        await Assert.That(context.Editor.Focuses).IsEqualTo(1);
    }

    [Test]
    public async Task A_document_that_cannot_be_read_back_is_not_saved_and_does_not_leave_saving_all_waiting()
    {
        using var context = new EditorContext();
        var editor = context.RenderSaving();
        context.Editor.Fails();
        await editor.InvokeAsync(editor.Instance.Changed);

        var saved = await editor.Instance.SaveAllAsync().WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(saved).IsFalse();
        await Assert.That(context.Saved).IsEmpty();
        await Assert.That(editor.Instance.Status).IsEqualTo(DocumentSaveStatus.NotSaved);
    }

    /// <summary>A bUnit context with the editor island and a clock, recording what the editor saves.</summary>
    private sealed class EditorContext : BunitContext
    {
        public const string Document = """{"type":"doc","content":[{"type":"paragraph","content":[{"type":"text","text":"Seeds"}]}]}""";

        public EditorContext(bool holdMount = false, bool holdImport = false)
        {
            Services.AddSingleton<TimeProvider>(Time);
            Editor = new TestEditor(JSInterop);
            if (holdMount)
            {
                Services.AddSingleton(Editor.HoldingMount(JSInterop.JSRuntime));
            }
            else if (holdImport)
            {
                Services.AddSingleton(Editor.HoldingImport(JSInterop.JSRuntime));
            }

            Editor.Contains(Document);
        }

        public FakeTimeProvider Time { get; } = new();

        public TestEditor Editor { get; }

        public List<string> Saved { get; } = [];

        public List<DocumentSaveStatus> Statuses { get; } = [];

        public Func<Task<DocumentSaveResult>> Outcome { get; set; } = () => Task.FromResult(DocumentSaveResult.Saved);

        public object? MountOptions => Editor.Mounts.Invocations["mount"].Single().Arguments[1];

        public IRenderedComponent<DocumentEditor> RenderSaving(Action<ComponentParameterCollectionBuilder<DocumentEditor>>? more = null) =>
            Render<DocumentEditor>(parameters =>
            {
                parameters
                    .Add(editor => editor.Label, "Content")
                    .Add(editor => editor.Save, async json =>
                    {
                        Saved.Add(System.Text.Encoding.UTF8.GetString(json.Span));
                        return await Outcome();
                    })
                    .Add(editor => editor.StatusChanged, status => Statuses.Add(status));
                more?.Invoke(parameters);
            });
    }
}
