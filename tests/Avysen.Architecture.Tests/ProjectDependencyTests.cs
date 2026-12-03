namespace Avysen.Architecture.Tests;

/// <summary>
/// Enforces the project reference rules in docs/architecture.md: Core references no other
/// Avysen project, Data and UI reference only Core, and so UI never references Data.
/// </summary>
public class ProjectDependencyTests
{
    public static IEnumerable<string> RestrictedProjects() => DependencyRules.RestrictedProjects();

    [Test]
    public async Task Every_source_project_has_a_dependency_rule()
    {
        var withoutRule = Repository.SourceProjectNames()
            .Where(name => !DependencyRules.Allowed.ContainsKey(name))
            .ToList();

        await Assert.That(withoutRule).IsEmpty()
            .Because("each project under src needs an entry in DependencyRules");
    }

    [Test]
    [MethodDataSource(nameof(RestrictedProjects))]
    public async Task Project_file_references_only_allowed_projects(string projectName)
    {
        var forbidden = Repository.ProjectReferencesOf(projectName)
            .Where(reference => !IsAllowed(projectName, reference))
            .ToList();

        await Assert.That(forbidden).IsEmpty()
            .Because($"{projectName}.csproj may reference only {Describe(projectName)}");
    }

    [Test]
    [MethodDataSource(nameof(RestrictedProjects))]
    public async Task Compiled_assembly_references_only_allowed_projects(string projectName)
    {
        var forbidden = System.Reflection.Assembly.Load(projectName)
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? "")
            .Where(reference => reference.StartsWith("Avysen.", StringComparison.Ordinal))
            .Where(reference => !IsAllowed(projectName, reference))
            .ToList();

        await Assert.That(forbidden).IsEmpty()
            .Because($"{projectName}.dll may reference only {Describe(projectName)}");
    }

    private static bool IsAllowed(string projectName, string reference) =>
        DependencyRules.Allowed[projectName]?.Contains(reference) ?? true;

    private static string Describe(string projectName) =>
        DependencyRules.Allowed[projectName] is { Count: > 0 } allowed
            ? string.Join(", ", allowed.Order())
            : "no other Avysen project";
}
