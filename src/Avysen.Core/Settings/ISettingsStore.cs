namespace Avysen.Core.Settings;

/// <summary>Reads and writes settings by name (decision 0014). Values are JSON.</summary>
public interface ISettingsStore
{
    /// <summary>The stored JSON for a setting, or null if it has never been set.</summary>
    Task<string?> FindValueAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>Stores a setting's JSON, adding the setting if it is new.</summary>
    Task SaveValueAsync(string name, string json, CancellationToken cancellationToken = default);
}
