using Microsoft.AspNetCore.Components.Web;

namespace Avysen.UI.Layout;

/// <summary>One app-wide keyboard shortcut, as the keyboard help lists it.</summary>
/// <param name="Keys">The keys to press together, as shown to the user, such as <c>Ctrl</c> and <c>/</c>.</param>
/// <param name="AriaKeys">The same keys in <c>aria-keyshortcuts</c> form, such as <c>Control+/</c>.</param>
/// <param name="Action">What the shortcut does.</param>
public sealed record KeyboardShortcut(IReadOnlyList<string> Keys, string AriaKeys, string Action);

/// <summary>The app-wide keyboard shortcuts. Each one added here is listed by Ctrl+/.</summary>
public static class KeyboardShortcuts
{
    public static readonly KeyboardShortcut ShowShortcuts = new(["Ctrl", "/"], "Control+/", "Show keyboard shortcuts");

    public static readonly KeyboardShortcut NewTask = new(["Ctrl", "N"], "Control+N", "New task");

    public static IReadOnlyList<KeyboardShortcut> All { get; } = [NewTask, ShowShortcuts];

    /// <summary>Ctrl+/. Layouts that need Shift to type a slash still count, as does the slash key itself.</summary>
    public static bool IsShowShortcuts(KeyboardEventArgs e) =>
        e.CtrlKey && !e.AltKey && !e.MetaKey && (e.Key == "/" || e.Code == "Slash");

    /// <summary>Ctrl+N, by the key or by its position on the keyboard.</summary>
    public static bool IsNewTask(KeyboardEventArgs e) =>
        e.CtrlKey && !e.AltKey && !e.MetaKey && !e.ShiftKey && (e.Key is "n" or "N" || e.Code == "KeyN");
}
