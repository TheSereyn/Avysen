using Avysen.Core.Settings;

namespace Avysen.Core.Tests.Settings;

/// <summary>Settings held in memory, for services that read and write them.</summary>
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
