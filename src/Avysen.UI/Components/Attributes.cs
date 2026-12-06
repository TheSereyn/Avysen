namespace Avysen.UI.Components;

/// <summary>Joins a component's own attributes with those passed to it.</summary>
internal static class Attributes
{
    /// <summary>A component's classes, then any passed to it.</summary>
    public static string Classes(IReadOnlyDictionary<string, object>? passed, params ReadOnlySpan<string?> own)
    {
        var classes = new List<string>();
        foreach (var name in own)
        {
            if (!string.IsNullOrEmpty(name))
            {
                classes.Add(name);
            }
        }

        if (passed?.GetValueOrDefault("class") is string { Length: > 0 } extra)
        {
            classes.Add(extra);
        }

        return string.Join(' ', classes);
    }
}
