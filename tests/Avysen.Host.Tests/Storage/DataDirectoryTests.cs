using Avysen.Host.Storage;

namespace Avysen.Host.Tests.Storage;

public class DataDirectoryTests
{
    private static readonly string _home = OperatingSystem.IsWindows() ? @"C:\Users\test" : "/home/test";

    [Test]
    public async Task Windows_uses_local_app_data()
    {
        var path = DataDirectory.Resolve(null, Variables(("LOCALAPPDATA", @"C:\Users\test\AppData\Local")), isWindows: true, _home);

        await Assert.That(path).IsEqualTo(Path.Combine(@"C:\Users\test\AppData\Local", "Avysen"));
    }

    [Test]
    public async Task Linux_uses_xdg_data_home()
    {
        var path = DataDirectory.Resolve(null, Variables(("XDG_DATA_HOME", "/home/test/.data")), isWindows: false, "/home/test");

        await Assert.That(path).IsEqualTo(Path.Combine("/home/test/.data", "avysen"));
    }

    [Test]
    public async Task Linux_falls_back_to_the_xdg_default()
    {
        var path = DataDirectory.Resolve(null, Variables(), isWindows: false, "/home/test");

        await Assert.That(path).IsEqualTo(Path.Combine("/home/test", ".local", "share", "avysen"));
    }

    [Test]
    public async Task Linux_ignores_a_relative_xdg_data_home()
    {
        var path = DataDirectory.Resolve(null, Variables(("XDG_DATA_HOME", "relative")), isWindows: false, "/home/test");

        await Assert.That(path).IsEqualTo(Path.Combine("/home/test", ".local", "share", "avysen"));
    }

    [Test]
    public async Task Flatpak_uses_the_sandboxed_data_home()
    {
        // Inside the sandbox Flatpak points XDG_DATA_HOME at the app's own data folder.
        var path = DataDirectory.Resolve(
            null,
            Variables(("FLATPAK_ID", "com.thesereyn.Avysen"), ("XDG_DATA_HOME", "/home/test/.var/app/com.thesereyn.Avysen/data")),
            isWindows: false,
            "/home/test");

        await Assert.That(path).IsEqualTo(Path.Combine("/home/test/.var/app/com.thesereyn.Avysen/data", "avysen"));
    }

    [Test]
    public async Task Flatpak_without_xdg_data_home_still_uses_the_app_data_folder()
    {
        var path = DataDirectory.Resolve(null, Variables(("FLATPAK_ID", "com.thesereyn.Avysen")), isWindows: false, "/home/test");

        await Assert.That(path).IsEqualTo(Path.Combine("/home/test", ".var", "app", "com.thesereyn.Avysen", "data", "avysen"));
    }

    [Test]
    public async Task A_configured_directory_overrides_the_platform_default()
    {
        var configured = Path.Combine(Path.GetTempPath(), "avysen-configured");

        var path = DataDirectory.Resolve(configured, Variables(("XDG_DATA_HOME", "/elsewhere")), OperatingSystem.IsWindows(), _home);

        await Assert.That(path).IsEqualTo(Path.GetFullPath(configured));
    }

    [Test]
    public async Task A_configured_directory_can_start_with_home()
    {
        var path = DataDirectory.Resolve("~/Avysen data", Variables(), OperatingSystem.IsWindows(), _home);

        await Assert.That(path).IsEqualTo(Path.GetFullPath(Path.Combine(_home, "Avysen data")));
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task An_empty_setting_means_the_platform_default(string configured)
    {
        var path = DataDirectory.Resolve(configured, Variables(), isWindows: false, "/home/test");

        await Assert.That(path).IsEqualTo(Path.Combine("/home/test", ".local", "share", "avysen"));
    }

    private static Func<string, string?> Variables(params (string Name, string Value)[] variables) =>
        name => variables.FirstOrDefault(variable => variable.Name == name).Value;
}
