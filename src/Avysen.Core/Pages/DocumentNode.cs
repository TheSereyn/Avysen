using System.Text.Json;
using System.Text.Json.Serialization;

namespace Avysen.Core.Pages;

/// <summary>A node of a page's content, in the editor's JSON form. <see cref="DocumentSchema"/> says which are allowed.</summary>
public sealed class DocumentNode
{
    [JsonPropertyName("type")]
    public required string Type { get; init; }

    [JsonPropertyName("attrs")]
    public Dictionary<string, JsonElement>? Attrs { get; init; }

    [JsonPropertyName("content")]
    public List<DocumentNode>? Content { get; init; }

    [JsonPropertyName("marks")]
    public List<DocumentMark>? Marks { get; init; }

    [JsonPropertyName("text")]
    public string? Text { get; init; }
}

/// <summary>A mark on a run of text, such as bold or a link.</summary>
public sealed class DocumentMark
{
    [JsonPropertyName("type")]
    public required string Type { get; init; }

    [JsonPropertyName("attrs")]
    public Dictionary<string, JsonElement>? Attrs { get; init; }
}

/// <summary>A page's content can't be saved or opened, because it isn't a document <see cref="DocumentSchema"/> allows.</summary>
/// <remarks>The message names the rule it breaks, never the content.</remarks>
public sealed class InvalidDocumentException(string message, Exception? innerException = null) : Exception(message, innerException);
