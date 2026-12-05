using System.Text.Json;

namespace Avysen.Core.Settings;

/// <summary>Typed access to the settings stored in the database.</summary>
public sealed class SettingsService(ISettingsStore store)
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerOptions.Strict)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>The setting's value, or its default if it has never been set or can't be read.</summary>
    public async Task<T> GetAsync<T>(SettingKey<T> key, CancellationToken cancellationToken = default)
    {
        var json = await store.FindValueAsync(key.Name, cancellationToken);
        if (json is null)
        {
            return key.Default;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, _json) ?? key.Default;
        }
        catch (JsonException)
        {
            // A value this version can't read, perhaps written by a newer one, falls back to the default.
            return key.Default;
        }
    }

    public Task SetAsync<T>(SettingKey<T> key, T value, CancellationToken cancellationToken = default) =>
        store.SaveValueAsync(key.Name, JsonSerializer.Serialize(value, _json), cancellationToken);
}
