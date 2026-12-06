using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Avysen.Host.ControlChannel;

// The control channel's message types, defined in one place. Each message is one line of JSON
// with a "type" property. Adding a message type is a design change (see docs/architecture.md).

/// <summary>A message the host sends to the shell.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = ControlMessages.TypeProperty)]
[JsonDerivedType(typeof(ReadyMessage), "ready")]
[JsonDerivedType(typeof(CaptureShortcutMessage), "captureShortcut")]
[JsonDerivedType(typeof(NotifyMessage), "notify")]
[JsonDerivedType(typeof(RestartMessage), "restart")]
public abstract record HostMessage;

/// <summary>Kestrel is listening on <paramref name="Port"/> on the loopback address.</summary>
public sealed record ReadyMessage(int Port) : HostMessage;

/// <summary>
/// The shortcut that opens quick capture, as an Electron accelerator such as <c>Control+Alt+Space</c>.
/// Sent after ready and whenever the user changes it (decision 0015).
/// </summary>
public sealed record CaptureShortcutMessage(string Accelerator) : HostMessage;

/// <summary>
/// Show a desktop notification, such as the outcome of a backup started from the tray (decision 0016).
/// The text never holds record content or file paths.
/// </summary>
public sealed record NotifyMessage(string Title, string Body) : HostMessage;

/// <summary>Stop the host and start it again, to finish a restore (decision 0016).</summary>
public sealed record RestartMessage : HostMessage;

/// <summary>A message the shell sends to the host.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = ControlMessages.TypeProperty)]
[JsonDerivedType(typeof(QuitMessage), "quit")]
[JsonDerivedType(typeof(BackUpNowMessage), "backUpNow")]
public abstract record ShellMessage;

/// <summary>Shut down cleanly.</summary>
public sealed record QuitMessage : ShellMessage;

/// <summary>Take a manual backup: Back up now in the tray menu (decision 0016).</summary>
public sealed record BackUpNowMessage : ShellMessage;

/// <summary>The outcome of reading one line from the shell.</summary>
public abstract record ShellLine;

/// <summary>A known message.</summary>
public sealed record ParsedShellLine(ShellMessage Message) : ShellLine;

/// <summary>Well-formed, but of a type this host does not know.</summary>
public sealed record UnknownShellLine(string Type) : ShellLine;

/// <summary>Not a valid message. <paramref name="Reason"/> never contains the line itself.</summary>
public sealed record InvalidShellLine(string Reason) : ShellLine;

/// <summary>Writes host messages and reads shell messages.</summary>
public static class ControlMessages
{
    public const string TypeProperty = "type";

    private static readonly JsonSerializerOptions _options = new(JsonSerializerOptions.Strict)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly IReadOnlySet<string> _shellMessageTypes = typeof(ShellMessage)
        .GetCustomAttributes<JsonDerivedTypeAttribute>()
        .Select(attribute => (string)attribute.TypeDiscriminator!)
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>Serialises a message as a single line of JSON, without the line ending.</summary>
    public static string Serialize(HostMessage message) =>
        JsonSerializer.Serialize(message, _options);

    public static ShellLine Parse(string line)
    {
        string type;
        try
        {
            using var document = JsonDocument.Parse(line);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty(TypeProperty, out var typeElement)
                || typeElement.ValueKind != JsonValueKind.String)
            {
                return new InvalidShellLine("The message is not a JSON object with a string \"type\".");
            }

            type = typeElement.GetString()!;
        }
        catch (JsonException)
        {
            return new InvalidShellLine("The line is not valid JSON.");
        }

        if (!_shellMessageTypes.Contains(type))
        {
            return new UnknownShellLine(type);
        }

        try
        {
            return new ParsedShellLine(JsonSerializer.Deserialize<ShellMessage>(line, _options)!);
        }
        catch (JsonException)
        {
            return new InvalidShellLine($"The \"{type}\" message does not match its definition.");
        }
    }
}
