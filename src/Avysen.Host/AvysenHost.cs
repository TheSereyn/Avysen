using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using Avysen.UI;
using Avysen.UI.Home;

namespace Avysen.Host;

/// <summary>Builds the host: Kestrel on the loopback address serving the Blazor UI.</summary>
public static class AvysenHost
{
    /// <summary>
    /// Configuration key for a fixed port, honoured only in the Development environment so the
    /// Dev Container can forward it. Everywhere else the host takes a random free port.
    /// </summary>
    public const string DevelopmentPortKey = "Avysen:DevelopmentPort";

    public static WebApplication Create(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ApplicationName = typeof(AvysenHost).Assembly.GetName().Name,
        });

        var port = builder.Environment.IsDevelopment()
            ? builder.Configuration.GetValue(DevelopmentPortKey, 0)
            : 0;

        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, port));

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(CreateAppInfo());
        builder.Services.AddRazorComponents()
            .AddInteractiveServerComponents();

        var app = builder.Build();

        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/Error", createScopeForErrors: true);
        }

        app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
        app.UseAntiforgery();

        app.MapStaticAssets();
        app.MapRazorComponents<App>()
            .AddInteractiveServerRenderMode();

        return app;
    }

    private static AppInfo CreateAppInfo()
    {
        var version = typeof(AvysenHost).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

        // Drop the source revision suffix ("+<commit>") from the displayed version.
        var plusIndex = version.IndexOf('+', StringComparison.Ordinal);
        if (plusIndex >= 0)
        {
            version = version[..plusIndex];
        }

        return new AppInfo(version, RuntimeInformation.FrameworkDescription);
    }
}
