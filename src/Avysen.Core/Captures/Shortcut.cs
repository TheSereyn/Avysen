using System.Diagnostics.CodeAnalysis;

namespace Avysen.Core.Captures;

/// <summary>
/// A key combination for a system-wide shortcut: modifiers and one key. Its text form is an Electron
/// accelerator, such as <c>Control+Alt+Space</c>, which the shell registers as it is.
/// </summary>
public sealed record Shortcut(bool Control, bool Alt, bool Shift, bool Super, string Key)
{
    /// <summary>Ctrl+Alt+Space, the quick capture shortcut until the user picks another.</summary>
    public static readonly Shortcut DefaultCapture = new(Control: true, Alt: true, Shift: false, Super: false, "Space");

    /// <summary>The accelerator: modifiers in a fixed order, then the key, joined by <c>+</c>.</summary>
    public string Accelerator => string.Join('+', Parts(control: "Control", super: "Super"));

    /// <summary>The keys as shown to the user, such as Ctrl, Alt and Space.</summary>
    public IReadOnlyList<string> DisplayKeys => Parts(control: "Ctrl", super: "Super");

    /// <summary>The same keys in <c>aria-keyshortcuts</c> form, such as <c>Control+Alt+Space</c>.</summary>
    public string AriaKeys => string.Join('+', Parts(control: "Control", super: "Meta"));

    /// <summary>
    /// Whether this can be a system-wide shortcut: a letter, digit, function key or Space, with
    /// Ctrl, Alt or Super. Shift alone isn't enough, as Shift and a key just types a character.
    /// </summary>
    public bool IsValid => IsKey(Key) && (Control || Alt || Super);

    /// <summary>Reads an accelerator this type wrote. Anything else, or an invalid shortcut, fails.</summary>
    public static bool TryParse(string? accelerator, [NotNullWhen(true)] out Shortcut? shortcut)
    {
        shortcut = null;
        var parts = (accelerator ?? "").Split('+');
        if (parts.Length < 2)
        {
            return false;
        }

        var modifiers = parts[..^1];
        if (modifiers.Distinct(StringComparer.Ordinal).Count() != modifiers.Length
            || modifiers.Any(modifier => modifier is not ("Control" or "Alt" or "Shift" or "Super")))
        {
            return false;
        }

        var parsed = new Shortcut(modifiers.Contains("Control"), modifiers.Contains("Alt"), modifiers.Contains("Shift"), modifiers.Contains("Super"), parts[^1]);
        if (!parsed.IsValid || parsed.Accelerator != accelerator)
        {
            return false;
        }

        shortcut = parsed;
        return true;
    }

    /// <summary>The keys a shortcut can end with: A to Z, 0 to 9, F1 to F24 and Space.</summary>
    public static bool IsKey(string key) =>
        key == "Space"
        || (key.Length == 1 && (key[0] is >= 'A' and <= 'Z' or >= '0' and <= '9'))
        || (key.Length is 2 or 3 && key[0] == 'F' && int.TryParse(key[1..], out var number) && number is >= 1 and <= 24 && key[1] != '0');

    private string[] Parts(string control, string super) =>
    [
        .. Control ? [control] : Array.Empty<string>(),
        .. Alt ? ["Alt"] : Array.Empty<string>(),
        .. Shift ? ["Shift"] : Array.Empty<string>(),
        .. Super ? [super] : Array.Empty<string>(),
        Key,
    ];
}
