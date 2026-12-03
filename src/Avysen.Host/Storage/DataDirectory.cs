namespace Avysen.Host.Storage;

/// <summary>
/// Resolves the folder that holds the database, logs and backups (docs/architecture.md):
/// <c>$XDG_DATA_HOME/avysen</c> on Linux, which inside the Flatpak is
/// <c>~/.var/app/com.thesereyn.Avysen/data/avysen</c>, and <c>%LOCALAPPDATA%\Avysen</c> on Windows.
/// </summary>
public static class DataDirectory
{
    /// <summary>Configuration key that overrides the data directory, for example in appsettings.json.</summary>
    public const string ConfigurationKey = "Avysen:DataDirectory";

    public static string Resolve(IConfiguration configuration) =>
        Resolve(
            configuration[ConfigurationKey],
            Environment.GetEnvironmentVariable,
            OperatingSystem.IsWindows(),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>The platform rules, with their inputs passed in so they can be tested on any platform.</summary>
    public static string Resolve(string? configured, Func<string, string?> environment, bool isWindows, string home)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(ExpandHome(Environment.ExpandEnvironmentVariables(configured.Trim()), home));
        }

        if (isWindows)
        {
            var localAppData = environment("LOCALAPPDATA");
            if (string.IsNullOrEmpty(localAppData))
            {
                localAppData = Path.Combine(home, "AppData", "Local");
            }

            return Path.Combine(localAppData, "Avysen");
        }

        // Flatpak sets XDG_DATA_HOME to ~/.var/app/<app id>/data; elsewhere it is usually ~/.local/share.
        var dataHome = environment("XDG_DATA_HOME");
        if (string.IsNullOrEmpty(dataHome) || !Path.IsPathRooted(dataHome))
        {
            var flatpakId = environment("FLATPAK_ID");
            dataHome = string.IsNullOrEmpty(flatpakId)
                ? Path.Combine(home, ".local", "share")
                : Path.Combine(home, ".var", "app", flatpakId, "data");
        }

        return Path.Combine(dataHome, "avysen");
    }

    private static string ExpandHome(string path, string home) =>
        path == "~" ? home
        : path.StartsWith("~/", StringComparison.Ordinal) ? Path.Combine(home, path[2..])
        : path;
}
