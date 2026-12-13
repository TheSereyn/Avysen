using Avysen.Core.Settings;

namespace Avysen.UI.Components;

/// <summary>The widths a resizable margin can have, in pixels, and where each screen's is kept.</summary>
internal static class MarginWidth
{
    public const int Minimum = 200;
    public const int Maximum = 420;

    /// <summary>The width until it's changed, and what a double-click returns to.</summary>
    public const int Default = 270;

    /// <summary>How far an arrow key moves it.</summary>
    public const int Step = 16;

    public static int Clamp(int width) => Math.Clamp(width, Minimum, Maximum);

    /// <summary>The setting that keeps the width of the margin on the screen with this ID.</summary>
    public static SettingKey<int> SettingFor(string screenId) => new($"margin.{screenId}.width", Default);
}
