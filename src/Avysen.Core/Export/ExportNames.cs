using System.Text;

namespace Avysen.Core.Export;

/// <summary>
/// Names for exported files and folders that are safe on Linux and Windows alike, whatever a page or file was
/// called in Avysen.
/// </summary>
public static class ExportNames
{
    /// <summary>The longest name given, extension included, well inside every file system's limit.</summary>
    public const int MaxLength = 100;

    private const string Untitled = "Untitled";

    // Names Windows keeps for devices, with or without an extension.
    private static readonly HashSet<string> _reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>
    /// A name made safe: without characters either system refuses in a name, runs of spaces as one, no space
    /// or dot at the end, never a device name, and at most <see cref="MaxLength"/> characters with its
    /// extension kept. A name with nothing left is Untitled.
    /// </summary>
    public static string ForFile(string? name)
    {
        var clean = new StringBuilder();
        foreach (var character in name ?? "")
        {
            if (char.IsWhiteSpace(character) || char.IsControl(character))
            {
                if (clean.Length > 0 && clean[^1] != ' ')
                {
                    clean.Append(' ');
                }
            }
            else if (character is not ('<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*'))
            {
                clean.Append(character);
            }
        }

        var result = Shorten(clean.ToString().Trim().TrimEnd('.', ' '));
        if (result.Length == 0)
        {
            return Untitled;
        }

        return _reserved.Contains(result.Split('.')[0].TrimEnd()) ? "_" + result : result;
    }

    /// <summary>A name not yet in <paramref name="used"/>, compared without case, which it is then added to: "Seeds (2).png".</summary>
    public static string Unique(string name, ISet<string> used)
    {
        var candidate = name;
        for (var number = 2; !used.Add(candidate); number++)
        {
            candidate = Numbered(name, number);
        }

        return candidate;
    }

    /// <summary>The first of a name, then "name (2)" and on, that <paramref name="taken"/> says is free.</summary>
    public static string Free(string name, Func<string, bool> taken)
    {
        var candidate = name;
        for (var number = 2; taken(candidate); number++)
        {
            candidate = $"{name} ({number})";
        }

        return candidate;
    }

    private static string Numbered(string name, int number)
    {
        var extension = Path.GetExtension(name);
        var stem = extension.Length > 0 && extension.Length < name.Length ? name[..^extension.Length] : name;
        extension = stem.Length == name.Length ? "" : extension;
        return $"{stem} ({number}){extension}";
    }

    private static string Shorten(string name)
    {
        if (name.Length <= MaxLength)
        {
            return name;
        }

        // Keep the extension, which says what the file is.
        var extension = Path.GetExtension(name);
        extension = extension.Length is > 1 and <= 16 ? extension : "";
        return name[..(MaxLength - extension.Length)].TrimEnd('.', ' ') + extension;
    }
}
