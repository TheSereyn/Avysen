namespace Avysen.Architecture.Tests;

/// <summary>
/// Which Avysen projects each project under src may reference, from docs/architecture.md.
/// A null entry means the project may reference any of them.
/// </summary>
internal static class DependencyRules
{
    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>?> Allowed =
        new Dictionary<string, IReadOnlySet<string>?>
        {
            ["Avysen.Core"] = new HashSet<string>(),
            ["Avysen.Data"] = new HashSet<string> { "Avysen.Core" },
            ["Avysen.UI"] = new HashSet<string> { "Avysen.Core" },
            ["Avysen.Host"] = null,
        };

    /// <summary>The projects whose references are restricted.</summary>
    public static IEnumerable<string> RestrictedProjects() =>
        Allowed.Where(rule => rule.Value is not null).Select(rule => rule.Key);
}
