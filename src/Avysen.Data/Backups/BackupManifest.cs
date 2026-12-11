using System.Text.Json;
using System.Text.Json.Serialization;
using Avysen.Core.Backups;

namespace Avysen.Data.Backups;

/// <summary>
/// <c>manifest.json</c> in a backup archive (decision 0016): what made the backup and when, the
/// schema it holds, a record count per table, and the size and SHA-256 of every other file in it. It also says
/// whether attachments were left out by choice (decision 0024), so that isn't taken for a backup of data that had
/// none. A manifest from before that choice doesn't say, and left none out.
/// </summary>
public sealed record BackupManifest(
    int Format,
    string Kind,
    DateTimeOffset CreatedAt,
    string AppVersion,
    string? SchemaVersion,
    IReadOnlyDictionary<string, long> Records,
    IReadOnlyList<BackupFile> Files,
    bool AttachmentsLeftOut = false)
{
    /// <summary>The manifest format this version writes and reads.</summary>
    public const int CurrentFormat = 1;

    public const string FileName = "manifest.json";

    private static readonly JsonSerializerOptions _json = new(JsonSerializerOptions.Strict)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public string ToJson() => JsonSerializer.Serialize(this, _json);

    /// <exception cref="JsonException">The text isn't a manifest.</exception>
    public static BackupManifest FromJson(string json) =>
        JsonSerializer.Deserialize<BackupManifest>(json, _json) ?? throw new JsonException("The manifest is empty.");

    public BackupKind? ParsedKind => BackupNames.TryParseKind(Kind, out var kind) ? kind : null;
}

/// <summary>One file in a backup archive: its path inside the archive, size in bytes and SHA-256 in lowercase hex.</summary>
public sealed record BackupFile(string Path, long Size, string Sha256);
