using System.Globalization;
using System.Text.RegularExpressions;

namespace Avysen.Architecture.Tests;

/// <summary>Checks the colours in tokens.css: that they match DESIGN.md, and that they can be read in both themes.</summary>
public partial class DesignTokenTests
{
    private const double TextContrast = 4.5;
    private const double ControlContrast = 3;

    private static readonly string[] _backgrounds = ["ground", "sidebar", "surface", "raised", "accent-soft"];
    private static readonly string[] _areas = ["red", "amber", "green", "teal", "blue", "purple", "pink", "grey"];

    private static readonly Lazy<IReadOnlyDictionary<string, (string Light, string Dark)>> _colours = new(ReadColours);

    public static IEnumerable<(string Colour, string Background, double Minimum)> Pairs()
    {
        foreach (var background in _backgrounds)
        {
            foreach (var text in (string[])["text", "muted", "accent", "accent-strong", "danger", "warn"])
            {
                yield return (text, background, TextContrast);
            }

            yield return ("control", background, ControlContrast);
            foreach (var area in _areas)
            {
                yield return ("area-" + area, background, ControlContrast);
            }
        }

        yield return ("on-accent", "accent", TextContrast);
        yield return ("on-accent", "accent-strong", TextContrast);
        yield return ("on-toast", "toast", TextContrast);
        foreach (var text in (string[])["text", "warn", "danger"])
        {
            yield return (text, "warn-soft", TextContrast);
        }
    }

    [Test]
    [MethodDataSource(nameof(Pairs))]
    public async Task Colour_can_be_read_on_its_background(string colour, string background, double minimum)
    {
        var (colourPair, backgroundPair) = (_colours.Value[colour], _colours.Value[background]);

        await Assert.That(Contrast(colourPair.Light, backgroundPair.Light)).IsGreaterThanOrEqualTo(minimum).Because("light theme");
        await Assert.That(Contrast(colourPair.Dark, backgroundPair.Dark)).IsGreaterThanOrEqualTo(minimum).Because("dark theme");
    }

    [Test]
    public async Task The_shells_pages_and_windows_use_the_same_colours()
    {
        var shell = Path.Combine(Repository.Root.FullName, "shell");
        var copies = ShellColourPattern().Matches(await File.ReadAllTextAsync(Path.Combine(shell, "static", "shell.css")));
        await Assert.That(copies.Count).IsGreaterThan(0);
        foreach (Match copy in copies)
        {
            await Assert.That((copy.Groups["light"].Value, copy.Groups["dark"].Value)).IsEqualTo(_colours.Value[copy.Groups["name"].Value]).Because(copy.Value);
        }

        var (light, dark) = _colours.Value["ground"];
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(shell, "src", "main.ts"))).Contains($"nativeTheme.shouldUseDarkColors ? '{dark}' : '{light}'");
    }

    [Test]
    public async Task Every_colour_is_the_one_in_the_design()
    {
        var design = await File.ReadAllTextAsync(Path.Combine(Repository.Root.FullName, "DESIGN.md"));

        foreach (var (name, (light, dark)) in _colours.Value)
        {
            var row = design.Split('\n').SingleOrDefault(line => name.StartsWith("area-", StringComparison.Ordinal)
                ? line.StartsWith($"| {name["area-".Length..]} |", StringComparison.OrdinalIgnoreCase)
                : line.StartsWith('|') && line.Split('|')[1].Contains($"`--{name}`", StringComparison.Ordinal));

            await Assert.That(row).IsNotNull().Because($"DESIGN.md should list --{name}");
            await Assert.That(row!).Contains(light);
            await Assert.That(row!).Contains(dark);
        }
    }

    [Test]
    public async Task Every_area_colour_has_a_class()
    {
        var css = ReadTokens();

        foreach (var area in _areas)
        {
            await Assert.That(css).Contains($".area-colour-{area} {{ --area-colour: var(--area-{area}); }}");
        }
    }

    private static string ReadTokens() =>
        File.ReadAllText(Path.Combine(Repository.SourceDirectory.FullName, "Avysen.UI", "wwwroot", "tokens.css"));

    private static IReadOnlyDictionary<string, (string Light, string Dark)> ReadColours() =>
        ColourPattern().Matches(ReadTokens()).ToDictionary(
            match => match.Groups["name"].Value,
            match => (match.Groups["light"].Value, match.Groups["dark"].Value));

    /// <summary>The contrast ratio WCAG defines, from 1 to 21.</summary>
    private static double Contrast(string first, string second)
    {
        var (a, b) = (Luminance(first), Luminance(second));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(string hex)
    {
        double Channel(int start)
        {
            var value = int.Parse(hex.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(1)) + (0.7152 * Channel(3)) + (0.0722 * Channel(5));
    }

    [GeneratedRegex(@"--(?<name>[a-z-]+): light-dark\((?<light>#[0-9a-f]{6}), (?<dark>#[0-9a-f]{6})\);")]
    private static partial Regex ColourPattern();

    [GeneratedRegex(@"--(?<name>[a-z-]+): light-dark\((?<light>#[0-9a-f]{6}), (?<dark>#[0-9a-f]{6})\)")]
    private static partial Regex ShellColourPattern();
}
