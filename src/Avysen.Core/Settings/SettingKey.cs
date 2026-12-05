namespace Avysen.Core.Settings;

/// <summary>A named setting with its type and the value used until the user changes it.</summary>
public sealed record SettingKey<T>(string Name, T Default);
