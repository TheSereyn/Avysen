using Avysen.Core.Export;
using Avysen.Core.Pages;
using Avysen.Core.Tasks;

namespace Avysen.Core.Tests.Export;

/// <summary>Markdown export (#152): each fixture document is written as its expected file, byte for byte.</summary>
public class MarkdownWriterTests
{
    private static readonly Guid _linkedPage = Guid.Parse("0193a1b2-0000-7000-8000-000000000001");
    private static readonly Guid _home = Guid.Parse("0193a1b2-0000-7000-8000-000000000002");
    private static readonly Guid _image = Guid.Parse("0193a1b2-0000-7000-8000-000000000010");
    private static readonly Guid _file = Guid.Parse("0193a1b2-0000-7000-8000-000000000011");
    private static readonly Guid _task = Guid.Parse("0193a1b2-0000-7000-8000-000000000020");

    private static readonly MarkdownSources _sources = new()
    {
        Title = "Garden plan: 2027 *draft*",
        Date = new DateOnly(2026, 12, 10),
        LinkTexts = new Dictionary<(RecordKind, Guid), string>
        {
            [(RecordKind.Page, _linkedPage)] = "Seed [swap] list",
            [(RecordKind.Area, _home)] = "Home",
        },
        Files = new Dictionary<Guid, string>
        {
            [_image] = "Garden plan files/Seedlings.png",
            [_file] = "Garden plan files/Plan (2).pdf",
        },
        Tasks = new Dictionary<Guid, TaskSnapshot>
        {
            [_task] = new("Water the *beans*", WorkTaskStatus.InProgress, "12 December 2026", Priority.High),
        },
        TaskLists = new Dictionary<TaskListEmbed, TaskListSnapshot>
        {
            [TaskListEmbed.From(_home.ToString(), true, "open", "any", "any")] = new("Open tasks in Home and its sub-areas", [
                new("Sow leeks", WorkTaskStatus.ToDo, null, Priority.None),
                new("Order compost", WorkTaskStatus.Waiting, "14 December 2026, 09:30", Priority.Low),
            ]),
            [TaskListEmbed.From("any", true, "done", "any", "high")] = new("Done tasks in any area, high priority", []),
            [TaskListEmbed.From("this", false, "waiting", "today", "any")] = new("Waiting tasks, due today", null),
        },
    };

    [Test]
    [Arguments("blocks")]
    [Arguments("embeds")]
    public async Task A_document_is_written_as_its_expected_file(string fixture)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Export", "Fixtures");
        var document = DocumentSchema.Read(await File.ReadAllBytesAsync(Path.Combine(folder, fixture + ".json")));

        var markdown = MarkdownWriter.Write(document, _sources);

        await Assert.That(markdown).IsEqualTo(await File.ReadAllTextAsync(Path.Combine(folder, fixture + ".md")));
    }

    [Test]
    public async Task An_empty_page_is_its_title()
    {
        var markdown = MarkdownWriter.Write(DocumentSchema.Empty(), new MarkdownSources { Title = "# Notes", Date = new DateOnly(2026, 12, 10) });

        await Assert.That(markdown).IsEqualTo("# \\# Notes\n");
    }
}
