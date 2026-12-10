using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avysen.Core.Pages;
using Avysen.Core.Tasks;

namespace Avysen.Core.Export;

/// <summary>
/// Writes a page's document as GitHub-flavoured Markdown. Tables, checklists and code use GitHub's forms;
/// a callout is a quote labelled Note; embedded tasks and task lists are quotes holding what they showed on
/// the day of the export; links to pages and Areas are their titles as plain text. Text is escaped so that
/// it reads back as the same text, never as Markdown or HTML.
/// </summary>
public static partial class MarkdownWriter
{
    /// <summary>The page as Markdown: its title as the first heading, then its content, ending with a newline.</summary>
    public static string Write(DocumentNode document, MarkdownSources sources)
    {
        var blocks = new List<string> { "# " + HeadingText(EscapeLines(Escape(sources.Title, inTable: false))) };
        blocks.AddRange(Blocks(document.Content, sources));
        return string.Join("\n\n", blocks.Where(block => block.Length > 0)) + "\n";
    }

    /// <summary>
    /// The blocks in order. Two lists in a row with the same kind of marker would read back as one, so an empty
    /// comment goes between them.
    /// </summary>
    private static IEnumerable<string> Blocks(IReadOnlyList<DocumentNode>? nodes, MarkdownSources sources)
    {
        DocumentNode? previous = null;
        foreach (var node in nodes ?? [])
        {
            if (previous is not null && IsList(previous) && IsList(node) && (previous.Type == "orderedList") == (node.Type == "orderedList"))
            {
                yield return "<!-- -->";
            }

            yield return Block(node, sources);
            previous = node;
        }
    }

    private static string Block(DocumentNode node, MarkdownSources sources) => node.Type switch
    {
        "paragraph" => Inline(node.Content, sources, inTable: false),
        // The page title is the file's only top-level heading, so the document's headings are a level down, as the app draws them.
        "heading" => new string('#', Math.Clamp(Int(node, "level") ?? 1, 1, 3) + 1) + " " + HeadingText(Inline(node.Content, sources, inTable: false)),
        "blockquote" => Quote(Join(Blocks(node.Content, sources))),
        "callout" => Quote("**Note**\n\n" + Join(Blocks(node.Content, sources))),
        "codeBlock" => Code(node),
        "horizontalRule" => "---",
        "bulletList" => List(node, sources, _ => "- "),
        "orderedList" => List(node, sources, index => $"{(Int(node, "start") ?? 1) + index}. "),
        "taskList" => List(node, sources, index => Bool(node.Content![index], "checked") ? "- [x] " : "- [ ] "),
        "table" => Table(node, sources),
        "image" => Image(node, sources),
        "attachment" => Attachment(node, sources),
        "taskRef" => TaskEmbed(node, sources),
        "taskQuery" => TaskListEmbedBlock(node, sources),
        _ => Join(Blocks(node.Content, sources)),
    };

    /// <summary>A heading's text, with a # it ends with escaped, which would otherwise be taken as closing the heading.</summary>
    private static string HeadingText(string text) => text.EndsWith('#') ? text[..^1] + "\\#" : text;

    private static string Join(IEnumerable<string> blocks) => string.Join("\n\n", blocks.Where(block => block.Length > 0));

    /// <summary>Every line behind "> ", and an empty one behind ">" alone.</summary>
    private static string Quote(string text) =>
        string.Join("\n", text.Split('\n').Select(line => line.Length == 0 ? ">" : "> " + line));

    /// <summary>Each line after the first indented to sit under the item's text.</summary>
    private static string Indent(string text, int width) =>
        string.Join("\n", text.Split('\n').Select((line, index) => index == 0 || line.Length == 0 ? line : new string(' ', width) + line));

    private static string List(DocumentNode list, MarkdownSources sources, Func<int, string> marker)
    {
        var items = list.Content ?? [];
        // An item with more than its first paragraph and lists inside it makes the list loose, with a blank line between items.
        var loose = items.Any(item => (item.Content ?? []).Skip(1).Any(child => !IsList(child)));
        var written = items.Select((item, index) =>
        {
            var prefix = marker(index);
            var parts = new StringBuilder();
            var children = item.Content ?? [];
            for (var child = 0; child < children.Count; child++)
            {
                var text = Block(children[child], sources);
                if (child > 0)
                {
                    parts.Append(IsList(children[child]) && !loose ? "\n" : "\n\n");
                }

                parts.Append(text);
            }

            return prefix + Indent(parts.ToString(), prefix.Length);
        });
        return string.Join(loose ? "\n\n" : "\n", written);
    }

    private static bool IsList(DocumentNode node) => node.Type is "bulletList" or "orderedList" or "taskList";

    private static string Code(DocumentNode node)
    {
        var text = string.Concat((node.Content ?? []).Select(child => child.Text));
        var fence = new string('`', Math.Max(3, LongestRun(text, '`') + 1));
        var language = String(node, "language") ?? "";
        return $"{fence}{language}\n{text}{(text.Length > 0 ? "\n" : "")}{fence}";
    }

    private static string Table(DocumentNode table, MarkdownSources sources)
    {
        var rows = (table.Content ?? []).Select(row => row.Content ?? []).Where(cells => cells.Count > 0).ToList();
        if (rows.Count == 0)
        {
            return "";
        }

        var columns = rows.Max(cells => cells.Count);
        string Row(IEnumerable<string> cells) => "| " + string.Join(" | ", cells) + " |";
        IEnumerable<string> Cells(List<DocumentNode> cells) =>
            Enumerable.Range(0, columns).Select(column => column < cells.Count ? Cell(cells[column], sources) : "");

        // GitHub's tables need a header row: the table's own, or an empty one.
        var hasHeader = rows[0].All(cell => cell.Type == "tableHeader");
        var lines = new List<string> { hasHeader ? Row(Cells(rows[0])) : Row(Enumerable.Repeat("", columns)) };
        lines.Add(Row(Enumerable.Range(0, columns).Select(column =>
            (column < rows[0].Count ? String(rows[0][column], "align") : null) switch
            {
                "left" => ":---",
                "center" => ":---:",
                "right" => "---:",
                _ => "---",
            })));
        lines.AddRange(rows.Skip(hasHeader ? 1 : 0).Select(cells => Row(Cells(cells))));
        return string.Join("\n", lines);
    }

    /// <summary>A cell on one line: its blocks, and the lines within them, joined by line breaks.</summary>
    private static string Cell(DocumentNode cell, MarkdownSources sources) =>
        string.Join("<br>", (cell.Content ?? []).Select(block => block.Type == "paragraph"
                ? Inline(block.Content, sources, inTable: true)
                : Block(block, sources).Replace("|", "\\|", StringComparison.Ordinal))
            .Where(text => text.Length > 0)
            .Select(text => text.Replace("\n", "<br>", StringComparison.Ordinal)));

    private static string Image(DocumentNode node, MarkdownSources sources)
    {
        var alt = String(node, "alt") ?? "";
        return Guid.TryParse(String(node, "id"), out var id) && sources.Files.TryGetValue(id, out var path)
            ? $"![{Escape(alt, inTable: false)}](<{path}>)"
            : Escape($"(Image not exported{(alt.Length > 0 ? $": {alt}" : "")})", inTable: false);
    }

    private static string Attachment(DocumentNode node, MarkdownSources sources)
    {
        var name = String(node, "name") ?? "";
        return Guid.TryParse(String(node, "id"), out var id) && sources.Files.TryGetValue(id, out var path)
            ? $"[{Escape(name, inTable: false)}](<{path}>)"
            : Escape($"(File not exported: {name})", inTable: false);
    }

    private static string TaskEmbed(DocumentNode node, MarkdownSources sources)
    {
        var heading = $"**Task** (as of {Day(sources.Date)})";
        return Guid.TryParse(String(node, "taskId"), out var id) && sources.Tasks.TryGetValue(id, out var task)
            ? Quote($"{heading}\n\n{TaskLine(task)}")
            : Quote($"{heading}\n\nThis task is in the trash or no longer exists.");
    }

    private static string TaskListEmbedBlock(DocumentNode node, MarkdownSources sources)
    {
        var settings = TaskListEmbed.From(String(node, "area"), node.Attrs?.GetValueOrDefault("subAreas") is { ValueKind: JsonValueKind.True or JsonValueKind.False } subAreas ? subAreas.GetBoolean() : null,
            String(node, "status"), String(node, "due"), String(node, "priority"));
        if (!sources.TaskLists.TryGetValue(settings, out var list))
        {
            return Quote($"**Task list** (as of {Day(sources.Date)})\n\nThis list wasn't exported.");
        }

        var heading = $"**Task list: {Escape(list.Summary, inTable: false)}** (as of {Day(sources.Date)})";
        var body = list.Tasks switch
        {
            null => "This page had no area, so there was no area to list tasks from.",
            [] => "No tasks.",
            var tasks => string.Join("\n", tasks.Select(TaskLine)),
        };
        return Quote($"{heading}\n\n{body}");
    }

    /// <summary>"- [ ] Water the beans (To do, due 12 December 2026, high priority)".</summary>
    private static string TaskLine(TaskSnapshot task)
    {
        var details = new List<string> { TaskLabels.Of(task.Status) };
        if (task.Due is { } due)
        {
            details.Add($"due {due}");
        }

        if (task.Priority != Priority.None)
        {
            details.Add($"{TaskLabels.Of(task.Priority).ToLowerInvariant()} priority");
        }

        var box = task.Status == WorkTaskStatus.Done ? "[x]" : "[ ]";
        return $"- {box} {Escape(task.Title, inTable: false)} ({string.Join(", ", details)})";
    }

    /// <summary>A day as the export writes it: 10 December 2026.</summary>
    public static string Day(DateOnly date) => date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>
    /// Inline content with its marks. Marks shared by neighbouring text stay open across it, and spaces at a
    /// mark's edges go outside it, as Markdown needs. Code takes no other marks in the editor, so it is written
    /// as one span.
    /// </summary>
    private static string Inline(IReadOnlyList<DocumentNode>? nodes, MarkdownSources sources, bool inTable)
    {
        var output = new StringBuilder();
        var open = new List<DocumentMark>();
        var items = nodes ?? [];
        for (var index = 0; index < items.Count; index++)
        {
            var node = items[index];
            var marks = Ordered(node.Marks);
            if (node.Type == "text" && marks.Any(mark => mark.Type == "code"))
            {
                // Neighbouring code is one span.
                var code = new StringBuilder(node.Text);
                while (index + 1 < items.Count && items[index + 1].Type == "text" && Ordered(items[index + 1].Marks).Any(mark => mark.Type == "code"))
                {
                    code.Append(items[++index].Text);
                }

                var keep = marks.Where(mark => mark.Type == "link").ToList();
                var span = CodeSpan(code.ToString(), inTable);
                Close(output, open, keep);
                output.Append(Open(output, open, keep, span));
                continue;
            }

            var text = node.Type switch
            {
                "text" => Escape(node.Text ?? "", inTable),
                "hardBreak" => "\\\n",
                "recordLink" => Escape(LinkText(node, sources), inTable),
                _ => "",
            };
            Close(output, open, marks);
            output.Append(Open(output, open, marks, text));
        }

        Close(output, open, []);
        return EscapeLines(output.ToString());
    }

    /// <summary>The marks in the order they are opened: a link outside the rest.</summary>
    private static List<DocumentMark> Ordered(List<DocumentMark>? marks) =>
        [.. (marks ?? []).OrderBy(mark => Array.IndexOf(_markOrder, mark.Type))];

    private static readonly string[] _markOrder = ["link", "bold", "italic", "strike", "code"];

    /// <summary>Closes open marks from the first that <paramref name="wanted"/> doesn't continue, with spaces before them moved after.</summary>
    private static void Close(StringBuilder output, List<DocumentMark> open, List<DocumentMark> wanted)
    {
        var keep = 0;
        while (keep < open.Count && keep < wanted.Count && SameMark(open[keep], wanted[keep]))
        {
            keep++;
        }

        if (keep == open.Count)
        {
            return;
        }

        var trailing = TakeTrailingSpaces(output);
        for (var index = open.Count - 1; index >= keep; index--)
        {
            output.Append(Closing(open[index]));
            open.RemoveAt(index);
        }

        output.Append(trailing);
    }

    /// <summary>
    /// Opens the marks in <paramref name="wanted"/> not yet open, after any spaces the text starts with, and gives
    /// the text left to write. Text that is only spaces opens nothing: the next text opens what it needs.
    /// </summary>
    private static string Open(StringBuilder output, List<DocumentMark> open, List<DocumentMark> wanted, string text)
    {
        var rest = text.TrimStart(' ');
        if (open.Count == wanted.Count || rest.Length == 0)
        {
            return text;
        }

        output.Append(' ', text.Length - rest.Length);
        foreach (var mark in wanted.Skip(open.Count))
        {
            output.Append(Opening(mark));
            open.Add(mark);
        }

        return rest;
    }

    private static string Opening(DocumentMark mark) => mark.Type switch
    {
        "link" => "[",
        "bold" => "**",
        "italic" => "*",
        "strike" => "~~",
        _ => "",
    };

    private static string Closing(DocumentMark mark) => mark.Type switch
    {
        "link" => $"]({Destination(mark)})",
        "bold" => "**",
        "italic" => "*",
        "strike" => "~~",
        _ => "",
    };

    private static string Destination(DocumentMark link)
    {
        var href = link.Attrs?.GetValueOrDefault("href") is { ValueKind: JsonValueKind.String } value ? value.GetString() ?? "" : "";
        href = href.Replace(" ", "%20", StringComparison.Ordinal).Replace("<", "%3C", StringComparison.Ordinal).Replace(">", "%3E", StringComparison.Ordinal);
        var title = link.Attrs?.GetValueOrDefault("title") is { ValueKind: JsonValueKind.String } t ? t.GetString() : null;
        return string.IsNullOrEmpty(title) ? $"<{href}>" : $"<{href}> \"{title.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
    }

    private static bool SameMark(DocumentMark a, DocumentMark b) =>
        a.Type == b.Type && (a.Type != "link" || Destination(a) == Destination(b));

    private static string TakeTrailingSpaces(StringBuilder output)
    {
        var count = 0;
        while (count < output.Length && output[output.Length - 1 - count] == ' ')
        {
            count++;
        }

        output.Length -= count;
        return new string(' ', count);
    }

    private static string CodeSpan(string text, bool inTable)
    {
        var ticks = new string('`', LongestRun(text, '`') + 1);
        var padded = text.StartsWith('`') || text.EndsWith('`') || (text.StartsWith(' ') && text.EndsWith(' ') && text.Trim().Length > 0) ? $" {text} " : text;
        var span = ticks + padded + ticks;
        return inTable ? span.Replace("|", "\\|", StringComparison.Ordinal) : span;
    }

    private static int LongestRun(string text, char character)
    {
        int longest = 0, run = 0;
        foreach (var c in text)
        {
            run = c == character ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        return longest;
    }

    private static string LinkText(DocumentNode node, MarkdownSources sources)
    {
        var kind = String(node, "kind") == "area" ? RecordKind.Area : RecordKind.Page;
        return Guid.TryParse(String(node, "id"), out var id) && sources.LinkTexts.TryGetValue((kind, id), out var text)
            ? text
            : kind == RecordKind.Area ? "Missing area" : "Missing page";
    }

    /// <summary>Text that reads back as itself: punctuation Markdown could take as syntax is escaped, and so is an entity.</summary>
    private static string Escape(string text, bool inTable)
    {
        var escaped = Entity().Replace(SyntaxCharacters().Replace(text, @"\$0"), @"\&");
        return inTable ? escaped.Replace("|", "\\|", StringComparison.Ordinal) : escaped;
    }

    /// <summary>
    /// Escapes what would start a block at the start of a line: a heading, quote, list item, rule or underline.
    /// Spaces a line starts with mean nothing in a paragraph, and four would make code, so they are dropped.
    /// </summary>
    private static string EscapeLines(string text) =>
        string.Join("\n", text.Split('\n').Select(line => BlockStart().Replace(line.TrimStart(' '), match =>
            match.Groups["number"].Value + "\\" + match.Groups["mark"].Value, 1)));

    [GeneratedRegex(@"[\\`*_\[\]<~]")]
    private static partial Regex SyntaxCharacters();

    [GeneratedRegex(@"&(?=#?[A-Za-z0-9]+;)")]
    private static partial Regex Entity();

    [GeneratedRegex(@"^(?:(?<number>\d{1,9})(?<mark>[.)])|(?<mark>[-+=#>]))")]
    private static partial Regex BlockStart();

    private static string? String(DocumentNode node, string name) =>
        node.Attrs?.GetValueOrDefault(name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static int? Int(DocumentNode node, string name) =>
        node.Attrs?.GetValueOrDefault(name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number) ? number : null;

    private static bool Bool(DocumentNode node, string name) =>
        node.Attrs?.GetValueOrDefault(name) is { ValueKind: JsonValueKind.True };
}
