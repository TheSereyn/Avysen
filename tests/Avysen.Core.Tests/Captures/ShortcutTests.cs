using Avysen.Core.Captures;
using Avysen.Core.Records;
using Avysen.Core.Settings;

namespace Avysen.Core.Tests.Captures;

public class ShortcutTests
{
    [Test]
    public async Task The_default_is_ctrl_alt_space()
    {
        var shortcut = Shortcut.DefaultCapture;

        await Assert.That(shortcut.Accelerator).IsEqualTo("Control+Alt+Space");
        await Assert.That(shortcut.DisplayKeys).IsEquivalentTo(["Ctrl", "Alt", "Space"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(shortcut.AriaKeys).IsEqualTo("Control+Alt+Space");
    }

    [Test]
    public async Task Writes_modifiers_in_a_fixed_order()
    {
        var shortcut = new Shortcut(Control: true, Alt: true, Shift: true, Super: true, "K");

        await Assert.That(shortcut.Accelerator).IsEqualTo("Control+Alt+Shift+Super+K");
        await Assert.That(shortcut.AriaKeys).IsEqualTo("Control+Alt+Shift+Meta+K");
    }

    [Test]
    [Arguments("Control+Alt+Space")]
    [Arguments("Super+K")]
    [Arguments("Alt+Shift+5")]
    [Arguments("Control+F12")]
    [Arguments("Alt+F1")]
    public async Task Reads_back_what_it_writes(string accelerator)
    {
        await Assert.That(Shortcut.TryParse(accelerator, out var shortcut)).IsTrue();
        await Assert.That(shortcut!.Accelerator).IsEqualTo(accelerator);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("Space")]
    [Arguments("Shift+K")]
    [Arguments("Alt+Control+Space")]
    [Arguments("Control+Control+K")]
    [Arguments("Ctrl+K")]
    [Arguments("Control+k")]
    [Arguments("Control+Enter")]
    [Arguments("Control+F25")]
    [Arguments("Control+F0")]
    [Arguments("Control+F01")]
    public async Task Refuses_anything_else(string? accelerator)
    {
        await Assert.That(Shortcut.TryParse(accelerator, out _)).IsFalse();
    }

    [Test]
    public async Task The_setting_falls_back_to_the_default_and_raises_a_change()
    {
        var store = new MemorySettingsStore();
        var service = new CaptureShortcutService(new SettingsService(store));
        Shortcut? announced = null;
        service.Changed += shortcut =>
        {
            announced = shortcut;
            return Task.CompletedTask;
        };

        await Assert.That(await service.GetAsync()).IsEqualTo(Shortcut.DefaultCapture);

        var chosen = new Shortcut(Control: true, Alt: false, Shift: true, Super: false, "K");
        await service.SetAsync(chosen);

        await Assert.That(await service.GetAsync()).IsEqualTo(chosen);
        await Assert.That(announced).IsEqualTo(chosen);
        await Assert.That(System.Text.Json.JsonSerializer.Deserialize<string>(store.Values["capture.shortcut"])).IsEqualTo("Control+Shift+K");

        store.Values["capture.shortcut"] = "\"Nonsense\"";
        await Assert.That(await service.GetAsync()).IsEqualTo(Shortcut.DefaultCapture);
    }

    [Test]
    public async Task Refuses_to_save_a_shortcut_that_cannot_work()
    {
        var store = new MemorySettingsStore();
        var service = new CaptureShortcutService(new SettingsService(store));

        await Assert.That(() => service.SetAsync(new Shortcut(Control: false, Alt: false, Shift: true, Super: false, "K"))).Throws<RuleException>();
        await Assert.That(store.Values).IsEmpty();
    }

    private sealed class MemorySettingsStore : ISettingsStore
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
