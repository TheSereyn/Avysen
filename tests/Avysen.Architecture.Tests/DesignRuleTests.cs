using System.Text.RegularExpressions;

namespace Avysen.Architecture.Tests;

/// <summary>Checks that the UI's source follows DESIGN.md: colours from the tokens, and controls from Components.</summary>
public partial class DesignRuleTests
{
    /// <summary>The raw controls allowed outside Components, and why.</summary>
    private static readonly Dictionary<string, string> _rawControls = new()
    {
        ["Layout/Sidebar.razor <button>"] = "Keyboard shortcuts looks like the links around it, not like a button.",
        ["Captures/QuickCapturePage.razor <input>"] = "The field is the whole window, and has no border of its own.",
        ["Settings/SettingsPage.razor <input>"] = "Recording a shortcut stops the keys from doing anything else, which only a raw element can ask for.",
    };

    private static readonly string _ui = Path.Combine(Repository.SourceDirectory.FullName, "Avysen.UI");

    [Test]
    public async Task Colours_are_written_only_in_the_tokens()
    {
        var found = Sources(".css").Where(file => file.Name != "wwwroot/tokens.css").SelectMany(file => ColoursInStyles(file.Text).Select(colour => $"{file.Name}: {colour}"))
            .Concat(Sources(".razor", ".cs", ".js").SelectMany(file => ColoursInMarkup(file.Text).Select(colour => $"{file.Name}: {colour}")));

        await Assert.That(found).IsEmpty();
    }

    [Test]
    public async Task Controls_come_from_the_shared_components()
    {
        var found = Sources(".razor").Where(file => !file.Name.StartsWith("Components/", StringComparison.Ordinal))
            .SelectMany(file => RawControls(file.Text).Select(control => $"{file.Name} <{control}>"));

        // Also fails when an exception is no longer needed.
        await Assert.That(found).IsEquivalentTo(_rawControls.Keys);
    }

    [Test]
    public async Task Nothing_is_styled_inline()
    {
        var found = Sources(".razor").Where(file => InlineStyle().IsMatch(file.Text)).Select(file => file.Name);

        await Assert.That(found).IsEmpty();
    }

    [Test]
    public async Task Fixed_overlays_do_not_move_the_window()
    {
        // The window's drag regions ignore the pointer and stacking order, so whatever is laid over the top of the
        // window must be no-drag (DESIGN.md, Window). The component marks it with the no-drag class, or its styles do.
        var sources = Sources(".razor", ".css").ToDictionary(file => file.Name, file => file.Text);
        var found = sources.Where(file => file.Key.EndsWith(".razor.css", StringComparison.Ordinal) && FixedPosition().IsMatch(CssComment().Replace(file.Value, "")))
            .Where(file => !file.Value.Contains("no-drag", StringComparison.Ordinal) && !sources.GetValueOrDefault(file.Key[..^".css".Length], "").Contains("no-drag", StringComparison.Ordinal))
            .Select(file => file.Key);

        await Assert.That(found).IsEmpty();
    }

    [Test]
    [Arguments("a { color: #fff; }")]
    [Arguments("a { border: 1px solid #0B6B4Fcc; }")]
    [Arguments("a { color: White; }")]
    [Arguments("a { background: linear-gradient(var(--ground), red) }")]
    [Arguments("a { box-shadow: 0 0 4px rgb(0 0 0 / 0.2); }")]
    [Arguments("a { color: oklch(50% 0.1 160); }")]
    [Arguments("a { --mine: hsl(1 2% 3%); }")]
    public async Task Finds_a_colour_in_styles(string css) => await Assert.That(ColoursInStyles(css)).Count().IsEqualTo(1);

    [Test]
    [Arguments("a { color: var(--accent); background: transparent; border-color: currentColor; }")]
    [Arguments(".red, #fade { color: inherit; }")]
    [Arguments("a { background: color-mix(in srgb, var(--accent) 10%, transparent); white-space: nowrap; }")]
    [Arguments("a { color: var(--area-red); }")]
    [Arguments("/* color: red; */ a { border: 1px solid Highlight; }")]
    public async Task Allows_tokens_and_the_systems_colours(string css) => await Assert.That(ColoursInStyles(css)).IsEmpty();

    [Test]
    [Arguments("""<path fill="#0b6b4f" />""", 1)]
    [Arguments("""<path stroke='green' />""", 1)]
    [Arguments("""element.style.color = "rgb(1, 2, 3)";""", 1)]
    [Arguments("""<path fill="none" stroke="currentColor" />""", 0)]
    [Arguments("""<a href="#content">Skip</a>""", 0)]
    public async Task Finds_a_colour_in_markup(string markup, int count) => await Assert.That(ColoursInMarkup(markup)).Count().IsEqualTo(count);

    [Test]
    [Arguments("""<button type="button">Go</button>""", 1)]
    [Arguments("<select\n  id=\"a\">", 1)]
    [Arguments("<textarea/>", 1)]
    [Arguments("@* <input> *@ <Button>Go</Button> <TextInput />", 0)]
    public async Task Finds_a_raw_control(string markup, int count) => await Assert.That(RawControls(markup)).Count().IsEqualTo(count);

    [Test]
    [Arguments("""<p style="color: inherit">""", true)]
    [Arguments("""<p class="a" style='@Style'>""", true)]
    [Arguments("<style>", true)]
    [Arguments("""<p data-style="a"> <link rel="stylesheet" />""", false)]
    public async Task Finds_an_inline_style(string markup, bool inline) => await Assert.That(InlineStyle().IsMatch(markup)).IsEqualTo(inline);

    /// <summary>The UI's source files, by their path within it, without what the build writes.</summary>
    private static IEnumerable<(string Name, string Text)> Sources(params string[] extensions) =>
        Directory.EnumerateFiles(_ui, "*", SearchOption.AllDirectories)
            .Where(file => extensions.Contains(Path.GetExtension(file)))
            .Select(file => (Path: file, Name: Path.GetRelativePath(_ui, file).Replace('\\', '/')))
            .Where(file => !file.Name.StartsWith("bin/", StringComparison.Ordinal) && !file.Name.StartsWith("obj/", StringComparison.Ordinal))
            .Select(file => (file.Name, File.ReadAllText(file.Path)));

    /// <summary>Colours in the values of a stylesheet's declarations, not in its selectors or the names of tokens.</summary>
    private static IEnumerable<string> ColoursInStyles(string css) =>
        Declaration().Matches(CssComment().Replace(css, ""))
            .Select(match => match.Groups["value"].Value)
            .SelectMany(value => Colour().Matches(value).Concat(NamedColour().Matches(value)))
            .Select(match => match.Value);

    private static IEnumerable<string> ColoursInMarkup(string markup) =>
        ColourAttribute().Matches(markup).Where(match => match.Groups["value"].Value is not ("none" or "currentColor"))
            .Concat(ColourFunction().Matches(markup))
            .Select(match => match.Value);

    private static IEnumerable<string> RawControls(string razor) =>
        RawControl().Matches(RazorComment().Replace(razor, "")).Select(match => match.Groups["name"].Value);

    [GeneratedRegex(@"position:\s*fixed")]
    private static partial Regex FixedPosition();

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex CssComment();

    [GeneratedRegex(@"@\*.*?\*@", RegexOptions.Singleline)]
    private static partial Regex RazorComment();

    [GeneratedRegex(@"(?<=[{;]\s*)[a-z-]+\s*:(?<value>[^;{}]*)(?=[;}])")]
    private static partial Regex Declaration();

    [GeneratedRegex(@"#[0-9a-f]{3,8}\b|\b(rgba?|hsla?|hwb|lab|lch|oklab|oklch|color)\(", RegexOptions.IgnoreCase)]
    private static partial Regex Colour();

    [GeneratedRegex(@"\b(rgba?|hsla?|hwb|oklab|oklch)\(", RegexOptions.IgnoreCase)]
    private static partial Regex ColourFunction();

    // The common names, and the endings of most others, such as darkblue and lightgrey.
    [GeneratedRegex(@"(?<![\w-])([a-z]*(white|black|red|green|blue|yellow|orange|purple|pink|gr[ae]y|brown|cyan|salmon|violet|orchid|khaki|coral|turquoise|goldenrod|magenta)|aqua(marine)?|azure|beige|crimson|fuchsia|gold|indigo|ivory|lavender|lime|maroon|navy|olive|silver|tan|teal|tomato)(?![\w-])", RegexOptions.IgnoreCase)]
    private static partial Regex NamedColour();

    [GeneratedRegex("""\b(fill|stroke|color|bgcolor|stop-color)=["'](?<value>[^"']*)["']""", RegexOptions.IgnoreCase)]
    private static partial Regex ColourAttribute();

    [GeneratedRegex(@"<(?<name>button|input|select|textarea)(?=[\s/>])")]
    private static partial Regex RawControl();

    [GeneratedRegex("""(?<=\s)style\s*=|<style\b""", RegexOptions.IgnoreCase)]
    private static partial Regex InlineStyle();
}
