using Avysen.Core.Settings;

namespace Avysen.Core.Tests.Settings;

public class SettingsServiceTests
{
    private static readonly SettingKey<int> _retention = new("backup.retention", 10);

    private static readonly SettingKey<Layout> _layout = new("test.layout", new Layout(2, true));

    public sealed record Layout(int Columns, bool Compact);

    [Test]
    public async Task A_setting_never_set_has_its_default()
    {
        var service = new SettingsService(new MemoryStore());

        await Assert.That(await service.GetAsync(_retention)).IsEqualTo(10);
    }

    [Test]
    public async Task A_value_set_is_read_back()
    {
        var service = new SettingsService(new MemoryStore());

        await service.SetAsync(_layout, new Layout(3, false));

        await Assert.That(await service.GetAsync(_layout)).IsEqualTo(new Layout(3, false));
    }

    [Test]
    public async Task Values_are_stored_as_camel_case_json()
    {
        var store = new MemoryStore();
        var service = new SettingsService(store);

        await service.SetAsync(_layout, new Layout(3, false));

        await Assert.That(store.Values["test.layout"]).IsEqualTo("""{"columns":3,"compact":false}""");
    }

    [Test]
    [Arguments("not json")]
    [Arguments("\"ten\"")]
    [Arguments("""{"columns":3,"compact":false,"columns":4}""")]
    public async Task A_value_that_cannot_be_read_falls_back_to_the_default(string stored)
    {
        var store = new MemoryStore();
        store.Values["backup.retention"] = stored;
        store.Values["test.layout"] = stored;
        var service = new SettingsService(store);

        await Assert.That(await service.GetAsync(_retention)).IsEqualTo(10);
        await Assert.That(await service.GetAsync(_layout)).IsEqualTo(_layout.Default);
    }

    private sealed class MemoryStore : ISettingsStore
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
}
