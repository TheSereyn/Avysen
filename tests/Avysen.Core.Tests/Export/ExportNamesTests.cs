using Avysen.Core.Export;

namespace Avysen.Core.Tests.Export;

/// <summary>Names of exported files, safe on Linux and Windows (#152).</summary>
public class ExportNamesTests
{
    [Test]
    [Arguments("Garden plan", "Garden plan")]
    [Arguments("Plan: 2027 / draft?", "Plan 2027 draft")]
    [Arguments("a<b>c\"d|e*f\\g", "abcdefg")]
    [Arguments("  Tabs\tand\nlines  ", "Tabs and lines")]
    [Arguments("Ends with dots...", "Ends with dots")]
    [Arguments("CON", "_CON")]
    [Arguments("con.txt", "_con.txt")]
    [Arguments("LPT1", "_LPT1")]
    [Arguments("Console", "Console")]
    [Arguments("", "Untitled")]
    [Arguments("???", "Untitled")]
    [Arguments("..", "Untitled")]
    public async Task A_name_is_made_safe_for_every_system(string name, string expected)
    {
        await Assert.That(ExportNames.ForFile(name)).IsEqualTo(expected);
    }

    [Test]
    public async Task A_long_name_is_shortened_keeping_its_extension()
    {
        var name = ExportNames.ForFile(new string('a', 300) + ".pdf");

        await Assert.That(name.Length).IsEqualTo(ExportNames.MaxLength);
        await Assert.That(name).EndsWith("a.pdf");
    }

    [Test]
    public async Task Names_in_one_folder_are_numbered_to_stay_apart_whatever_their_case()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string[] names = [.. new[] { "Seeds.png", "seeds.PNG", "Seeds.png", "README", "README" }.Select(name => ExportNames.Unique(name, used))];

        await Assert.That(names).IsEquivalentTo(["Seeds.png", "seeds (2).PNG", "Seeds (3).png", "README", "README (2)"]);
    }

    [Test]
    public async Task A_free_name_skips_those_taken()
    {
        var taken = new HashSet<string> { "Plan", "Plan (2)" };

        await Assert.That(ExportNames.Free("Plan", taken.Contains)).IsEqualTo("Plan (3)");
        await Assert.That(ExportNames.Free("Other", taken.Contains)).IsEqualTo("Other");
    }
}
