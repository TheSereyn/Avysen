using Avysen.Core.Captures;
using Microsoft.AspNetCore.Components.Web;

namespace Avysen.UI.Settings;

/// <summary>Turns a key press into a shortcut, by the key's position so it reads the same on any layout.</summary>
public static class ShortcutInput
{
    /// <summary>
    /// The shortcut pressed, which may not be valid, or null while only modifiers are held or the key
    /// has no name a shortcut can use.
    /// </summary>
    public static Shortcut? FromKeyboard(KeyboardEventArgs e)
    {
        var key = e.Code switch
        {
            "Space" => "Space",
            ['K', 'e', 'y', var letter] when letter is >= 'A' and <= 'Z' => letter.ToString(),
            ['D', 'i', 'g', 'i', 't', var digit] when digit is >= '0' and <= '9' => digit.ToString(),
            ['F', ..] when Shortcut.IsKey(e.Code) => e.Code,
            _ => null,
        };

        return key is null ? null : new Shortcut(e.CtrlKey, e.AltKey, e.ShiftKey, e.MetaKey, key);
    }
}
