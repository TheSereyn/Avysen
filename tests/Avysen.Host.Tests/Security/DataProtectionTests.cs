using System.Net;
using System.Text.Json;
using Avysen.Host.Tests.ControlChannel;

namespace Avysen.Host.Tests.Security;

/// <summary>Data protection keys live only in the host's memory (decision 0013), never in the user's folders.</summary>
public class DataProtectionTests
{
    [Test]
    public async Task Serving_the_app_writes_no_keys_outside_the_data_directory()
    {
        // Every folder the default key ring could use, pointed at one empty temporary folder.
        var home = Path.Combine(Path.GetTempPath(), "avysen-tests", "home-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(home);
        try
        {
            var environment = new Dictionary<string, string>
            {
                ["HOME"] = home,
                ["USERPROFILE"] = home,
                ["LOCALAPPDATA"] = Path.Combine(home, "AppData", "Local"),
                ["APPDATA"] = Path.Combine(home, "AppData", "Roaming"),
            };

            await using (var host = HostProcess.Start(environment, "--Avysen:ControlChannel=true"))
            {
                using var ready = JsonDocument.Parse(await host.ReadLineAsync() ?? "{}");
                var port = ready.RootElement.GetProperty("port").GetInt32();

                // The page prerenders an interactive component, whose state the host protects with data protection.
                using var client = await host.SignInAsync(port);
                using var response = await client.GetAsync("/today");
                await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
                await Assert.That(await response.Content.ReadAsStringAsync()).Contains("<!--Blazor:");

                await host.SendAsync("""{"type":"quit"}""");
                await Assert.That(await host.WaitForExitAsync()).IsEqualTo(0);
                await Assert.That(host.StandardError).DoesNotContain("DataProtection-Keys");
                await Assert.That(host.StandardError).DoesNotContain("No XML encryptor configured");
            }

            await Assert.That(Directory.EnumerateFileSystemEntries(home, "*", SearchOption.AllDirectories)).IsEmpty();
        }
        finally
        {
            Directory.Delete(home, recursive: true);
        }
    }
}
