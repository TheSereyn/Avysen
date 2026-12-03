using System.Xml.Linq;

namespace Avysen.Architecture.Tests;

internal static class Repository
{
    private static readonly Lazy<DirectoryInfo> _root = new(FindRoot);

    public static DirectoryInfo Root => _root.Value;

    public static DirectoryInfo SourceDirectory => new(Path.Combine(Root.FullName, "src"));

    public static IEnumerable<string> SourceProjectNames() =>
        SourceDirectory.EnumerateFiles("*.csproj", SearchOption.AllDirectories)
            .Select(file => Path.GetFileNameWithoutExtension(file.Name));

    /// <summary>The names of the projects that a project under src lists as project references.</summary>
    public static IReadOnlyList<string> ProjectReferencesOf(string projectName)
    {
        var projectFile = Path.Combine(SourceDirectory.FullName, projectName, projectName + ".csproj");
        var project = XDocument.Load(projectFile);

        return project.Descendants()
            .Where(element => element.Name.LocalName == "ProjectReference")
            .Select(element => element.Attribute("Include")?.Value ?? "")
            .Select(include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/')))
            .ToList();
    }

    private static DirectoryInfo FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Avysen.slnx")))
            {
                return directory;
            }
        }

        throw new InvalidOperationException($"Avysen.slnx was not found above {AppContext.BaseDirectory}.");
    }
}
