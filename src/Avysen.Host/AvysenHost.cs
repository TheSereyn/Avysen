using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using Avysen.Core.Areas;
using Avysen.Core.Attachments;
using Avysen.Core.Backups;
using Avysen.Core.Captures;
using Avysen.Core.Export;
using Avysen.Core.Pages;
using Avysen.Core.Settings;
using Avysen.Core.Tasks;
using Avysen.Core.Time;
using Avysen.Data.Areas;
using Avysen.Data.Attachments;
using Avysen.Data.Backups;
using Avysen.Data.Captures;
using Avysen.Data.Database;
using Avysen.Data.Export;
using Avysen.Data.Pages;
using Avysen.Data.Settings;
using Avysen.Data.Tasks;
using Avysen.Host.Attachments;
using Avysen.Host.Backups;
using Avysen.Host.ControlChannel;
using Avysen.Host.Housekeeping;
using Avysen.Host.Logging;
using Avysen.Host.Security;
using Avysen.Host.Storage;
using Avysen.UI;
using Avysen.UI.Areas;
using Avysen.UI.Captures;
using Avysen.UI.Layout;
using Avysen.UI.Pages;
using Avysen.UI.Settings;
using Avysen.UI.Tasks;
using Avysen.UI.Toasts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Configuration;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace Avysen.Host;

/// <summary>Builds the host: Kestrel on the loopback address serving the Blazor UI.</summary>
public static class AvysenHost
{
    /// <summary>
    /// Configuration key for a fixed port, honoured only in the Development environment so the
    /// Dev Container can forward it. Everywhere else the host takes a random free port.
    /// </summary>
    public const string DevelopmentPortKey = "Avysen:DevelopmentPort";

    /// <summary>
    /// Configuration key that turns on the control channel on standard input and output. The shell
    /// sets it when it starts the host; it is off for <c>dotnet run</c> and <c>dotnet watch</c>.
    /// </summary>
    public const string ControlChannelKey = "Avysen:ControlChannel";

    /// <summary>
    /// Configuration key for the one-time launch secret. The shell passes it in the
    /// <c>Avysen__LaunchSecret</c> environment variable, which the host clears once read.
    /// </summary>
    public const string LaunchSecretKey = "Avysen:LaunchSecret";

    /// <summary>
    /// How long stopping waits for open requests and connections. The shell ends the host forcibly
    /// if it has not stopped 10 seconds after quit, so this stays well inside that.
    /// </summary>
    public static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);

    private const string LaunchSecretVariable = "Avysen__LaunchSecret";

    public static WebApplication Create(string[] args) => Create(args, configure: null);

    /// <summary>
    /// Builds the host, letting <paramref name="configure"/> add to it before it is built. Only tests
    /// use this: end-to-end tests add their own pages, through <see cref="RouteAssemblies"/>, and the
    /// components those pages use.
    /// </summary>
    public static WebApplication Create(string[] args, Action<WebApplicationBuilder>? configure)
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

        builder.Services.Configure<HostOptions>(host => host.ShutdownTimeout = ShutdownTimeout);

        var dataDirectory = DataDirectory.Resolve(builder.Configuration);

        // Standard output belongs to the control channel, so console logging goes to standard error.
        builder.Services.Configure<ConsoleLoggerOptions>(console => console.LogToStandardErrorThreshold = LogLevel.Trace);

        // Rolling daily files in the data directory, with limits from Logging:File.
        builder.Services.AddSingleton<ILoggerProvider>(services => new FileLoggerProvider(
            Path.Combine(dataDirectory, FileLoggerProvider.FolderName),
            services.GetRequiredService<IOptionsMonitor<FileLoggerOptions>>(),
            services.GetRequiredService<TimeProvider>()));
        LoggerProviderOptions.RegisterProviderOptions<FileLoggerOptions, FileLoggerProvider>(builder.Services);

        if (builder.Configuration.GetValue(ControlChannelKey, false))
        {
            builder.Services.AddSingleton(_ => ControlChannelStreams.FromStandardStreams());
            builder.Services.AddHostedService<ControlChannelService>();
        }

        // Read the launch secret, then remove it from the environment so child processes never inherit it.
        builder.Services.AddSingleton(new SessionGate(builder.Configuration[LaunchSecretKey]));
        Environment.SetEnvironmentVariable(LaunchSecretVariable, null);

        // Request lines can carry the launch secret, so the hosting diagnostics stay quiet by default.
        builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<UserClock>();

        // Keys for antiforgery tokens and Blazor's protected state are held in memory for the life of the
        // process, like the session they serve, and never written to disk (decision 0013).
        builder.Services.AddDataProtection();
        builder.Services.Configure<KeyManagementOptions>(keys => keys.XmlRepository = new MemoryXmlRepository());
        // Its warning that keys are stored unencrypted does not apply to keys that are never stored.
        builder.Logging.AddFilter("Microsoft.AspNetCore.DataProtection.KeyManagement.XmlKeyManager", LogLevel.Error);

        var database = DatabaseLocation.InDirectory(dataDirectory);
        builder.Services.AddSingleton(database);
        builder.Services.AddDbContextFactory<AvysenDbContext>(options => options.UseSqlite(database.ConnectionString));
        var appInfo = CreateAppInfo();
        builder.Services.AddSingleton(new BackupStoreOptions(appInfo.Version));
        builder.Services.AddSingleton<BackupStore>();
        builder.Services.AddSingleton<IBackupStore>(services => services.GetRequiredService<BackupStore>());
        builder.Services.AddSingleton<BackupService>();
        builder.Services.AddSingleton<ShellNotifications>();
        builder.Services.AddSingleton<ExpectedSchema>();
        builder.Services.AddSingleton<IRestoreStore, RestoreStore>();
        builder.Services.AddSingleton<AppRestart>();
        builder.Services.AddSingleton<RestoreService>();
        builder.Services.AddSingleton<PendingRestore>();
        builder.Services.AddSingleton<DatabaseMigrator>();
        builder.Services.AddSingleton<ISettingsStore, SettingsStore>();
        builder.Services.AddSingleton<SettingsService>();
        builder.Services.AddSingleton<PendingSaves>();
        builder.Services.AddSingleton<IAreaStore, AreaStore>();
        builder.Services.AddSingleton<AreaService>();
        builder.Services.AddSingleton<ITaskStore, TaskStore>();
        builder.Services.AddSingleton<TaskService>();
        builder.Services.AddSingleton<ICaptureStore, CaptureStore>();
        builder.Services.AddSingleton<CaptureService>();
        builder.Services.AddSingleton<CaptureShortcutService>();
        builder.Services.AddSingleton<IPageStore, PageStore>();
        builder.Services.AddSingleton<PageService>();
        builder.Services.AddSingleton(AttachmentFolder.InDirectory(dataDirectory));
        builder.Services.AddSingleton<IAttachmentStore, AttachmentStore>();
        builder.Services.AddSingleton<AttachmentService>();
        builder.Services.AddSingleton<AttachmentCleanup>();
        builder.Services.AddSingleton<IExportStore>(new ExportStore(dataDirectory));
        builder.Services.AddSingleton<PageExportService>();
        builder.Services.AddSingleton<InboxChanges>();
        builder.Services.AddScoped<AreaTreeState>();
        builder.Services.AddScoped<AreaActions>();
        builder.Services.AddScoped<PageActions>();
        builder.Services.AddScoped<TaskChanges>();
        builder.Services.AddScoped<DayChanges>();
        builder.Services.AddScoped<ToastService>();
        builder.Services.AddHostedService<DatabaseStartup>();
        builder.Services.AddHostedService<BackupScheduler>();
        builder.Services.AddHostedService<HousekeepingService>();
        builder.Services.AddHostedService<PendingSavesService>();
        builder.Services.AddSingleton(appInfo);
        builder.Services.AddRazorComponents()
            .AddInteractiveServerComponents(options =>
            {
                // The live embeds the document editor mounts inside pages.
                options.RootComponents.RegisterForJavaScript<EmbeddedTask>(EmbeddedTask.Identifier);
                options.RootComponents.RegisterForJavaScript<EmbeddedTaskList>(EmbeddedTaskList.Identifier);
            });

        configure?.Invoke(builder);

        var app = builder.Build();

        app.UseMiddleware<LocalRequestGuard>();

        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/Error", createScopeForErrors: true);
        }

        app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
        app.UseAntiforgery();

        app.MapStaticAssets();
        app.MapAttachments();
        // LocalRequestGuard sends the whole Content-Security-Policy, including frame-ancestors.
        app.MapRazorComponents<App>()
            .AddInteractiveServerRenderMode(options => options.ContentSecurityFrameAncestorsPolicy = null)
            .AddAdditionalAssemblies([.. app.Services.GetService<RouteAssemblies>()?.Assemblies ?? []]);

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
