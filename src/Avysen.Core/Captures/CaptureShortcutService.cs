using Avysen.Core.Records;
using Avysen.Core.Settings;

namespace Avysen.Core.Captures;

/// <summary>
/// The shortcut that opens quick capture from anywhere. It is a setting in the database; the host
/// passes it to the shell, which registers it, whenever it changes.
/// </summary>
public sealed class CaptureShortcutService(SettingsService settings)
{
    public static readonly SettingKey<string> Setting = new("capture.shortcut", Shortcut.DefaultCapture.Accelerator);

    /// <summary>Raised after the shortcut is saved, with the new one.</summary>
    public event Func<Shortcut, Task>? Changed;

    /// <summary>The saved shortcut, or the default if none is saved or the saved one can't be read.</summary>
    public async Task<Shortcut> GetAsync(CancellationToken cancellationToken = default) =>
        Shortcut.TryParse(await settings.GetAsync(Setting, cancellationToken), out var shortcut) ? shortcut : Shortcut.DefaultCapture;

    /// <exception cref="RuleException">The shortcut can't be used system-wide.</exception>
    public async Task SetAsync(Shortcut shortcut, CancellationToken cancellationToken = default)
    {
        if (!shortcut.IsValid)
        {
            throw new RuleException("Use Ctrl, Alt or Super with a letter, digit, function key or Space.");
        }

        await settings.SetAsync(Setting, shortcut.Accelerator, cancellationToken);
        if (Changed is { } changed)
        {
            foreach (var handler in changed.GetInvocationList().Cast<Func<Shortcut, Task>>())
            {
                await handler(shortcut);
            }
        }
    }
}
