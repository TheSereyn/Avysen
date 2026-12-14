using System.Collections.Frozen;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Avysen.Core.Attachments;

namespace Avysen.Core.Pages;

/// <summary>
/// The node and mark types a page's content may hold, with their attributes, and how a document is
/// read, checked and written. The editor island mirrors this schema: <see cref="Describe"/> and the
/// island's own description must both match <c>editor/schema.json</c>, and a test on each side fails
/// when they don't. The island isn't trusted, so every document is checked whole before it's saved,
/// and stored ones again when they're opened. A document that breaks a rule is refused, never repaired.
/// </summary>
public static partial class DocumentSchema
{
    /// <summary>The version documents are written in now. Any change to the schema raises it; decision 0022 says when older documents need converting.</summary>
    public const int Version = 1;

    /// <summary>The largest document, as UTF-8 JSON.</summary>
    public const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>How deeply nodes may nest, counting the document itself.</summary>
    public const int MaxDepth = 40;

    public const int MaxHrefLength = 2048;

    public const int MaxTitleLength = 1000;

    private const int MaxColumnWidth = 100_000;

    // A code block's language becomes part of a class name, so it is one word of ordinary characters.
    private const string LanguagePattern = @"^[A-Za-z0-9_+#.\-]{1,64}$";

    private static readonly string[] _listTypes = ["1", "a", "A", "i", "I"];

    private const string Block = "block";
    private const string Inline = "inline";

    // Each level of nodes is an object and an array; marks and attributes add a few more.
    private const int MaxJsonDepth = (2 * MaxDepth) + 8;

    private static readonly JsonSerializerOptions _readOptions = new(JsonSerializerOptions.Strict) { MaxDepth = MaxJsonDepth };

    private static readonly JsonSerializerOptions _writeOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        MaxDepth = MaxJsonDepth,
        // Stored, never put into HTML, so text needn't be escaped beyond what JSON needs.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly FrozenDictionary<string, NodeSpec> _nodes = new Dictionary<string, NodeSpec>
    {
        ["doc"] = new("block+", ""),
        ["paragraph"] = new("inline*", Block),
        ["text"] = new("", Inline),
        ["hardBreak"] = new("", Inline),
        // A link to a page or an Area, shown with its target's current title, which the document doesn't hold.
        ["recordLink"] = new("", Inline, Attrs(("kind", null, value => IsOneOf(value, "page", "area")), ("id", null, IsRecordId))),
        ["heading"] = new("inline*", Block, Attrs(("level", 1, value => IsInt(value, 1, 3)))),
        ["blockquote"] = new("block+", Block),
        ["codeBlock"] = new("text*", Block, Attrs(("language", null, value => IsNull(value) || IsLanguage(value))), Marks: ""),
        ["horizontalRule"] = new("", Block),
        ["callout"] = new("block+", Block),
        ["bulletList"] = new("listItem+", "block list"),
        ["orderedList"] = new("listItem+", "block list", Attrs(
            ("start", 1, value => IsInt(value, int.MinValue, int.MaxValue)),
            ("type", null, value => IsNull(value) || IsOneOf(value, _listTypes)))),
        ["listItem"] = new("paragraph block*", ""),
        ["taskList"] = new("taskItem+", "block list"),
        ["taskItem"] = new("paragraph block*", "", Attrs(("checked", false, value => value.ValueKind is JsonValueKind.True or JsonValueKind.False))),
        ["table"] = new("tableRow+", Block),
        ["tableRow"] = new("(tableCell | tableHeader)*", ""),
        ["tableHeader"] = new("block+", "", CellAttrs()),
        ["tableCell"] = new("block+", "", CellAttrs()),
        // A file added to the page (Attachment), shown as an image; alt is its text for screen readers.
        ["image"] = new("", Block, Attrs(("id", null, IsRecordId), ("alt", "", value => IsString(value, 0, MaxTitleLength)))),
        // Any other file added to the page, offered as a download under the name it was added with.
        ["attachment"] = new("", Block, Attrs(("id", null, IsRecordId), ("name", null, value => IsString(value, 1, Attachment.NameMaxLength)))),
        ["taskRef"] = new("", Block, Attrs(("taskId", null, value => value.ValueKind == JsonValueKind.String && Guid.TryParseExact(value.GetString(), "D", out _)))),
        // A live list of tasks, by the settings of the task filter (TaskListEmbed); it stores no tasks.
        ["taskQuery"] = new("", Block, Attrs(
            ("area", TaskListEmbed.ThisArea, value => IsOneOf(value, TaskListEmbed.ThisArea, TaskListEmbed.AnyArea) || IsRecordId(value)),
            ("subAreas", true, value => value.ValueKind is JsonValueKind.True or JsonValueKind.False),
            ("status", "open", value => IsOneOf(value, [.. TaskListEmbed.StatusWords])),
            ("due", "any", value => IsOneOf(value, [.. TaskListEmbed.DueWords])),
            ("priority", "any", value => IsOneOf(value, [.. TaskListEmbed.PriorityWords])))),
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, MarkSpec> _marks = new Dictionary<string, MarkSpec>
    {
        ["link"] = new(Attrs(
            ("href", null, IsHref),
            ("title", null, value => IsNull(value) || IsString(value, 0, MaxTitleLength)))),
        ["bold"] = new(Attrs()),
        ["italic"] = new(Attrs()),
        ["strike"] = new(Attrs()),
        ["code"] = new(Attrs()),
    }.ToFrozenDictionary();

    // Each node's content expression, as a pattern over its children's types, each followed by a space.
    private static readonly FrozenDictionary<string, Regex> _contentPatterns =
        _nodes.ToFrozenDictionary(node => node.Key, node => ContentPattern(node.Value.Content));

    /// <summary>Reads a document, checks it whole, and returns it.</summary>
    /// <exception cref="InvalidDocumentException">It isn't strict JSON, is too large or too deep, or breaks the schema.</exception>
    public static DocumentNode Read(ReadOnlySpan<byte> json)
    {
        if (json.Length > MaxBytes)
        {
            throw new InvalidDocumentException("The document is larger than a page can hold.");
        }

        DocumentNode? document;
        try
        {
            document = JsonSerializer.Deserialize<DocumentNode>(json, _readOptions);
        }
        catch (JsonException exception)
        {
            // The message names a position in the document, never its text.
            throw new InvalidDocumentException("The document isn't strict JSON in the editor's form.", exception);
        }

        if (document is null || document.Type != "doc")
        {
            throw new InvalidDocumentException("A document must start with a doc node.");
        }

        Check(document, parent: null, depth: 1);
        return document;
    }

    /// <summary>Reads a stored document, as <see cref="Read(ReadOnlySpan{byte})"/>.</summary>
    public static DocumentNode Read(string json) => Read(System.Text.Encoding.UTF8.GetBytes(json));

    /// <summary>Writes a checked document in the form it is stored in.</summary>
    public static string Write(DocumentNode document) => JsonSerializer.Serialize(document, _writeOptions);

    /// <summary>An empty document: one empty paragraph, as the editor makes one.</summary>
    public static DocumentNode Empty() => new() { Type = "doc", Content = [new DocumentNode { Type = "paragraph" }] };

    /// <summary>Whether a document holds nothing: no blocks, or only empty paragraphs.</summary>
    public static bool IsEmpty(DocumentNode document) =>
        document.Content is null || document.Content.All(block => block.Type == "paragraph" && (block.Content is null || block.Content.Count == 0));

    /// <summary>A paragraph of plain text, or of a web link to <paramref name="href"/> showing the text.</summary>
    public static DocumentNode Paragraph(string text, string? href = null) => new()
    {
        Type = "paragraph",
        Content =
        [
            new DocumentNode
            {
                Type = "text",
                Text = text,
                Marks = href is null ? null :
                [
                    new DocumentMark
                    {
                        Type = "link",
                        Attrs = new() { ["href"] = JsonSerializer.SerializeToElement(href), ["title"] = JsonSerializer.SerializeToElement<string?>(null) },
                    },
                ],
            },
        ],
    };

    /// <summary>The records a document links to or embeds, each once.</summary>
    public static IReadOnlyList<(RecordKind Kind, Guid Id, LinkKind Link)> LinksOf(DocumentNode document)
    {
        var links = new HashSet<(RecordKind, Guid, LinkKind)>();
        var pending = new Stack<DocumentNode>([document]);
        while (pending.TryPop(out var node))
        {
            if (node.Type == "taskRef" && node.Attrs?.GetValueOrDefault("taskId") is { ValueKind: JsonValueKind.String } taskId)
            {
                links.Add((RecordKind.Task, Guid.Parse(taskId.GetString()!), LinkKind.Embed));
            }

            if (node.Type is "image" or "attachment" && node.Attrs?.GetValueOrDefault("id") is { ValueKind: JsonValueKind.String } attachmentId)
            {
                links.Add((RecordKind.Attachment, Guid.Parse(attachmentId.GetString()!), LinkKind.Embed));
            }

            if (node.Type == "recordLink" && node.Attrs is { } attrs
                && attrs.GetValueOrDefault("kind") is { ValueKind: JsonValueKind.String } kind
                && attrs.GetValueOrDefault("id") is { ValueKind: JsonValueKind.String } id)
            {
                links.Add((kind.GetString() == "page" ? RecordKind.Page : RecordKind.Area, Guid.Parse(id.GetString()!), LinkKind.Mention));
            }

            foreach (var child in node.Content ?? [])
            {
                pending.Push(child);
            }
        }

        return [.. links];
    }

    /// <summary>
    /// The schema as data: the limits on values and nesting, each node's attributes with their defaults, content expression and groups, and
    /// each mark's attributes. The editor island describes its own schema the same way, and both must
    /// equal <c>editor/schema.json</c>.
    /// </summary>
    public static JsonObject Describe()
    {
        var nodes = new JsonObject();
        foreach (var (name, spec) in _nodes)
        {
            var node = new JsonObject
            {
                ["attrs"] = DescribeAttrs(spec.Attrs),
                ["content"] = spec.Content,
                ["group"] = spec.Group,
            };
            if (spec.Marks is not null)
            {
                node["marks"] = spec.Marks;
            }

            nodes[name] = node;
        }

        var marks = new JsonObject();
        foreach (var (name, spec) in _marks)
        {
            marks[name] = new JsonObject { ["attrs"] = DescribeAttrs(spec.Attrs) };
        }

        var limits = new JsonObject
        {
            ["maxDepth"] = MaxDepth,
            ["hrefMaxLength"] = MaxHrefLength,
            ["titleMaxLength"] = MaxTitleLength,
            ["languagePattern"] = LanguagePattern,
            ["listTypes"] = new JsonArray([.. _listTypes.Select(type => JsonValue.Create(type))]),
            ["listStartMin"] = int.MinValue,
            ["listStartMax"] = int.MaxValue,
            ["columnWidthMax"] = MaxColumnWidth,
        };
        return new JsonObject { ["version"] = Version, ["limits"] = limits, ["nodes"] = nodes, ["marks"] = marks };
    }

    private static void Check(DocumentNode node, NodeSpec? parent, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new InvalidDocumentException($"Nodes may nest at most {MaxDepth} deep.");
        }

        if (!_nodes.TryGetValue(node.Type, out var spec))
        {
            throw new InvalidDocumentException("The document has a node of an unknown type.");
        }

        CheckAttrs(node.Attrs, spec.Attrs, "node");
        if (node.Type == "text")
        {
            if (string.IsNullOrEmpty(node.Text))
            {
                throw new InvalidDocumentException("A text node must have text.");
            }
        }
        else if (node.Text is not null)
        {
            throw new InvalidDocumentException("Only a text node may have text.");
        }

        CheckMarks(node, spec, parent);

        var children = node.Content ?? [];
        var types = string.Concat(children.Select(child => child.Type + " "));
        if (!_contentPatterns[node.Type].IsMatch(types))
        {
            throw new InvalidDocumentException("A node holds content its type doesn't allow.");
        }

        // Tables are simple: every row has the same number of cells, and none is merged with another.
        if (node.Type == "table" && children.Select(row => row.Content?.Count ?? 0).Distinct().ToList() is not [> 0])
        {
            throw new InvalidDocumentException("A table must be rectangular, with a cell in every row.");
        }

        foreach (var child in children)
        {
            Check(child, spec, depth + 1);
        }
    }

    private static void CheckMarks(DocumentNode node, NodeSpec spec, NodeSpec? parent)
    {
        if (node.Marks is not { Count: > 0 } marks)
        {
            return;
        }

        if (spec.Group != Inline || parent?.Marks == "")
        {
            throw new InvalidDocumentException("Marks are allowed only on text where its block allows them.");
        }

        if (marks.Select(mark => mark.Type).Distinct().Count() != marks.Count)
        {
            throw new InvalidDocumentException("A mark may appear only once on a node.");
        }

        foreach (var mark in marks)
        {
            if (!_marks.TryGetValue(mark.Type, out var markSpec))
            {
                throw new InvalidDocumentException("The document has a mark of an unknown type.");
            }

            CheckAttrs(mark.Attrs, markSpec.Attrs, "mark");
            if (mark.Type == "link" && mark.Attrs?.ContainsKey("href") != true)
            {
                throw new InvalidDocumentException("A link must have an address.");
            }
        }
    }

    private static void CheckAttrs(Dictionary<string, JsonElement>? attrs, FrozenDictionary<string, AttrSpec> specs, string what)
    {
        foreach (var (name, value) in attrs ?? [])
        {
            if (!specs.TryGetValue(name, out var spec))
            {
                throw new InvalidDocumentException($"A {what} has an attribute its type doesn't have.");
            }

            if (!spec.IsValid(value))
            {
                throw new InvalidDocumentException($"A {what} has an attribute with a value its type doesn't allow.");
            }
        }

        // An attribute left out takes its default, so one whose default isn't allowed must be given.
        foreach (var (name, spec) in specs)
        {
            if (attrs?.ContainsKey(name) != true && !spec.IsValid(JsonSerializer.SerializeToElement(spec.Default)))
            {
                throw new InvalidDocumentException($"A {what} is missing an attribute it needs.");
            }
        }
    }

    private static Regex ContentPattern(string expression)
    {
        if (expression.Length == 0)
        {
            return new Regex("^$", RegexOptions.CultureInvariant);
        }

        var terms = Terms().Matches(expression).Select(term =>
        {
            var names = term.Groups["names"].Value.Split('|', StringSplitOptions.TrimEntries)
                .SelectMany(name => _nodes.ContainsKey(name) ? [name] : _nodes.Where(node => node.Value.Group.Split(' ').Contains(name)).Select(node => node.Key))
                .ToList();
            if (names.Count == 0)
            {
                throw new InvalidOperationException($"The content expression {expression} names nothing in the schema.");
            }

            return $"(?:(?:{string.Join('|', names.Select(Regex.Escape))}) ){term.Groups["quantifier"].Value}";
        });
        return new Regex($"^{string.Concat(terms)}$", RegexOptions.CultureInvariant);
    }

    private static FrozenDictionary<string, AttrSpec> Attrs(params (string Name, object? Default, Func<JsonElement, bool> IsValid)[] attrs) =>
        attrs.ToFrozenDictionary(attr => attr.Name, attr => new AttrSpec(attr.Default, attr.IsValid));

    private static FrozenDictionary<string, AttrSpec> CellAttrs() => Attrs(
        // Kept for the editor's table extension; cells are never merged, so both are always 1.
        ("colspan", 1, value => IsInt(value, 1, 1)),
        ("rowspan", 1, value => IsInt(value, 1, 1)),
        ("colwidth", null, value => IsNull(value) || (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() <= 1000
            && value.EnumerateArray().All(width => IsInt(width, 0, MaxColumnWidth)))),
        ("align", null, value => IsNull(value) || IsOneOf(value, "left", "center", "right")));

    private static JsonObject DescribeAttrs(FrozenDictionary<string, AttrSpec> attrs)
    {
        var described = new JsonObject();
        foreach (var (name, spec) in attrs)
        {
            described[name] = JsonValue.Create(spec.Default);
        }

        return described;
    }

    private static bool IsNull(JsonElement value) => value.ValueKind == JsonValueKind.Null;

    private static bool IsInt(JsonElement value, int min, int max) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= min && number <= max;

    private static bool IsString(JsonElement value, int minLength, int maxLength) =>
        value.ValueKind == JsonValueKind.String && value.GetString()!.Length is var length && length >= minLength && length <= maxLength;

    private static bool IsOneOf(JsonElement value, params string[] allowed) =>
        value.ValueKind == JsonValueKind.String && allowed.Contains(value.GetString(), StringComparer.Ordinal);

    private static bool IsLanguage(JsonElement value) => value.ValueKind == JsonValueKind.String && Language().IsMatch(value.GetString()!);

    /// <summary>A link mark goes to an http or https address. Pages and Areas are linked by a <c>recordLink</c> node.</summary>
    private static bool IsHref(JsonElement value)
    {
        if (!IsString(value, 1, MaxHrefLength))
        {
            return false;
        }

        var href = value.GetString()!;
        return (Uri.TryCreate(href, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                && href.StartsWith(uri.Scheme + "://", StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(@"\G\s*(?:\((?<names>[^)]+)\)|(?<names>[A-Za-z]+))(?<quantifier>[*+]?)")]
    private static partial Regex Terms();

    // A record's ID in one spelling only, lowercase with hyphens, as the editor writes it.
    private static bool IsRecordId(JsonElement value) => value.ValueKind == JsonValueKind.String && RecordId().IsMatch(value.GetString()!);

    [GeneratedRegex(@"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$")]
    private static partial Regex RecordId();

    [GeneratedRegex(LanguagePattern)]
    private static partial Regex Language();

    private sealed record NodeSpec(string Content, string Group, FrozenDictionary<string, AttrSpec>? Attrs = null, string? Marks = null)
    {
        public FrozenDictionary<string, AttrSpec> Attrs { get; } = Attrs ?? FrozenDictionary<string, AttrSpec>.Empty;
    }

    private sealed record MarkSpec(FrozenDictionary<string, AttrSpec> Attrs);

    private sealed record AttrSpec(object? Default, Func<JsonElement, bool> IsValid);
}
