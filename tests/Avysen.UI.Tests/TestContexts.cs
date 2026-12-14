using System.Globalization;
using Avysen.Core.Areas;
using Avysen.Core.Attachments;
using Avysen.Core.Backups;
using Avysen.Core.Captures;
using Avysen.Core.Export;
using Avysen.Core.Pages;
using Avysen.Core.Settings;
using Avysen.Core.Tasks;
using Avysen.Core.Time;
using Avysen.UI.Areas;
using Avysen.UI.Captures;
using Avysen.UI.Layout;
using Avysen.UI.Pages;
using Avysen.UI.Settings;
using Avysen.UI.Tasks;
using Avysen.UI.Tests.Areas;
using Avysen.UI.Tests.Backups;
using Avysen.UI.Tests.Captures;
using Avysen.UI.Tests.Pages;
using Avysen.UI.Tests.Tasks;
using Avysen.UI.Toasts;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.UI.Tests;

/// <summary>A bUnit context with the services the layout and pages need, over in-memory stores.</summary>
internal sealed class AppTestContext : BunitContext
{
    public AppTestContext()
    {
        // Dates and times on screen follow the culture; pin one so the tests read the same everywhere.
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
        Time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/London"));
        Services.AddSingleton<TimeProvider>(Time);
        Services.AddSingleton<UserClock>();
        Services.AddSingleton<IAreaStore>(AreaStore);
        Services.AddSingleton<AreaService>();
        Services.AddSingleton<ITaskStore>(TaskStore);
        Services.AddSingleton<TaskService>();
        CaptureStore = new MemoryCaptureStore(TaskStore, Time, PageStore);
        Services.AddSingleton<ICaptureStore>(CaptureStore);
        Services.AddSingleton<CaptureService>();
        Services.AddSingleton<IPageStore>(PageStore);
        Services.AddSingleton<PageService>();
        Services.AddSingleton<IAttachmentStore>(AttachmentStore);
        Services.AddSingleton<AttachmentService>();
        Services.AddSingleton<IExportStore>(ExportStore);
        Services.AddSingleton<PageExportService>();
        Services.AddSingleton<ISettingsStore>(SettingsStore);
        Services.AddSingleton<SettingsService>();
        Services.AddSingleton<PendingSaves>();
        Services.AddSingleton<CaptureShortcutService>();
        Services.AddSingleton<InboxChanges>();
        Services.AddSingleton(new AppInfo("1.2.3", ".NET 10.0.0"));
        BackupStore = new MemoryBackupStore(Time);
        Services.AddSingleton<IBackupStore>(BackupStore);
        Services.AddSingleton<BackupService>();
        Services.AddSingleton<IRestoreStore>(RestoreStore);
        Services.AddSingleton(Restart);
        Services.AddSingleton<RestoreService>();
        Services.AddScoped<AreaTreeState>();
        Services.AddScoped<AreaActions>();
        Services.AddScoped<PageActions>();
        Services.AddScoped<TaskChanges>();
        Services.AddScoped<DayChanges>();
        Services.AddScoped<ToastService>();
        var menuModule = JSInterop.SetupModule("./_content/Avysen.UI/Components/Menu.razor.js");
        menuModule.SetupVoid("place", _ => true).SetVoidResult();
        menuModule.SetupVoid("focusVisible", _ => true).SetVoidResult();
        FocusKeeperModule = JSInterop.SetupModule("./_content/Avysen.UI/Components/FocusKeeper.razor.js");
        FocusKeeperModule.SetupVoid("watch", _ => true).SetVoidResult();
        FocusKeeperModule.SetupVoid("unwatch", _ => true).SetVoidResult();
        ToasterModule = JSInterop.SetupModule("./_content/Avysen.UI/Toasts/Toaster.razor.js");
        ToasterModule.SetupVoid("watch", _ => true).SetVoidResult();
        ToasterModule.SetupVoid("restoreFocus", _ => true).SetVoidResult();
        ListModule = JSInterop.SetupModule("./_content/Avysen.UI/Components/VirtualList.razor.js");
        ListModule.SetupVoid("watch", _ => true).SetVoidResult();
        ListModule.SetupVoid("unwatch", _ => true).SetVoidResult();
        // A plain browser has no window to control, which the helper answers with nothing.
        var windowControls = JSInterop.SetupModule("./_content/Avysen.UI/Layout/WindowControls.razor.js");
        windowControls.Setup<WindowControls.WindowState?>("start", _ => true).SetResult(null);
        windowControls.SetupVoid("stop", _ => true).SetVoidResult();
        TreeModule = JSInterop.SetupModule("./_content/Avysen.UI/Components/MarginTree.razor.js");
        TreeModule.SetupVoid("watchKeys", _ => true).SetVoidResult();
        TreeModule.SetupVoid("focusRow", _ => true).SetVoidResult();
        TreeModule.SetupVoid("revealRow", _ => true).SetVoidResult();
        TreeModule.Setup<string?>("focusedRow", _ => FocusedRowId is null).SetResult(null);
        SeparatorModule = JSInterop.SetupModule("./_content/Avysen.UI/Components/MarginSeparator.razor.js");
        SeparatorModule.SetupVoid("attach", _ => true).SetVoidResult();
        SeparatorModule.SetupVoid("show", _ => true).SetVoidResult();
        var pageModule = JSInterop.SetupModule("./_content/Avysen.UI/Components/Page.razor.js");
        pageModule.SetupVoid("watchLayout", _ => true).SetVoidResult();
        pageModule.SetupVoid("focusFirst", _ => true).SetVoidResult();
        pageModule.SetupVoid("makeModal", _ => true).SetVoidResult();
        pageModule.SetupVoid("release", _ => true).SetVoidResult();
        pageModule.SetupVoid("focusIfLost", _ => true).SetVoidResult();
        Editor = new TestEditor(JSInterop);
        // Getting the renderer builds the services, so this comes after every one is added.
        Renderer.SetRendererInfo(new RendererInfo("Server", isInteractive: true));
    }

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero));

    public MemoryAreaStore AreaStore { get; } = new();

    public MemoryTaskStore TaskStore { get; } = new();

    public MemoryCaptureStore CaptureStore { get; }

    public MemoryPageStore PageStore { get; } = new();

    public MemoryAttachmentStore AttachmentStore { get; } = new();

    public MemoryExportStore ExportStore { get; } = new();

    public TestEditor Editor { get; }

    /// <summary>The row of the margin tree that has focus, if one does, which the script reports.</summary>
    public Guid? FocusedRowId { get; private set; }

    /// <summary>Has focus in a row of the margin tree, as the script would find it.</summary>
    public void FocusRow(Guid id)
    {
        FocusedRowId = id;
        TreeModule.Setup<string?>("focusedRow", _ => FocusedRowId == id).SetResult(id.ToString());
    }

    /// <summary>The script beside the margin tree, which focuses a row that may not be drawn.</summary>
    public BunitJSModuleInterop TreeModule { get; }

    /// <summary>The script that keeps focus in a list of rows.</summary>
    public BunitJSModuleInterop FocusKeeperModule { get; }

    /// <summary>The script that puts focus back where it was when a toast goes.</summary>
    public BunitJSModuleInterop ToasterModule { get; }

    public BunitJSModuleInterop ListModule { get; }

    /// <summary>The script beside the margin's separator, which sets the margin's width.</summary>
    public BunitJSModuleInterop SeparatorModule { get; }

    public MemorySettingsStore SettingsStore { get; } = new();

    public MemoryBackupStore BackupStore { get; }

    public BackupService Backups => Services.GetRequiredService<BackupService>();

    public ScriptedRestoreStore RestoreStore { get; } = new();

    public AppRestart Restart { get; } = new();

    public AreaService Areas => Services.GetRequiredService<AreaService>();

    public TaskService Tasks => Services.GetRequiredService<TaskService>();

    public CaptureService Captures => Services.GetRequiredService<CaptureService>();

    public PageService Pages => Services.GetRequiredService<PageService>();

    public string CurrentUri => Services.GetRequiredService<NavigationManager>().Uri;

    /// <summary>A layout body showing one page, with its parameters by name.</summary>
    public static RenderFragment Page<TPage>(IReadOnlyDictionary<string, object?>? parameters = null) where TPage : IComponent => builder =>
    {
        builder.OpenComponent<TPage>(0);
        foreach (var (name, value) in parameters ?? new Dictionary<string, object?>())
        {
            builder.AddAttribute(1, name, value);
        }

        builder.CloseComponent();
    };
}

/// <summary>Settings in memory, as JSON text like the real store keeps them.</summary>
internal sealed class MemorySettingsStore : ISettingsStore
{
    public Dictionary<string, string> Values { get; } = [];

    public Task<string?> FindValueAsync(string name, CancellationToken cancellationToken = default) =>
        Task.FromResult(Values.GetValueOrDefault(name));

    public Task SaveValueAsync(string name, string json, CancellationToken cancellationToken = default)
    {
        Values[name] = json;
        return Task.CompletedTask;
    }
}
