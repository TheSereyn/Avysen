namespace Avysen.UI.Settings;

/// <summary>Facts about the running app, shown in About. Provided by the host.</summary>
public sealed record AppInfo(string Version, string Runtime);
