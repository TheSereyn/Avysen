using System.Globalization;

namespace Avysen.SampleData;

/// <summary>What to generate and where, from the command line.</summary>
internal sealed record SampleOptions(string DataDirectory, int Tasks, int Seed, int Pages = 0)
{
    public const int DefaultTasks = 500;
    public const int DefaultSeed = 1;
    public const int DefaultPages = 0;

    /// <summary>The full performance dataset's task count, from docs/product.md.</summary>
    public const int MaxTasks = 10_000;

    /// <summary>Well past the performance dataset's 2,000 pages, to try a very long tree.</summary>
    public const int MaxPages = 10_000;

    public const string Usage = """
        Fills an empty Avysen data directory with synthetic areas, tasks, captures and pages.

        Usage: dotnet run --project tools/Avysen.SampleData -- --data <directory> [--tasks <count>] [--pages <count>] [--seed <number>]

          --data   The data directory to fill. It is created if needed; its database must hold no areas, tasks or captures.
          --tasks  How many tasks, subtasks included, from 1 to 10000. Default 500.
          --pages  How many pages, in a tree several levels deep with some in areas, from 0 to 10000. Default 0.
          --seed   Seed for the random choices. The same seed and day give the same data. Default 1.
        """;

    /// <summary>Reads the arguments.</summary>
    /// <exception cref="ArgumentException">An argument is missing, unknown or out of range; the message says which.</exception>
    public static SampleOptions Parse(IReadOnlyList<string> args)
    {
        string? data = null;
        var tasks = DefaultTasks;
        var pages = DefaultPages;
        var seed = DefaultSeed;

        for (var i = 0; i < args.Count; i++)
        {
            var name = args[i];
            var value = i + 1 < args.Count ? args[++i] : throw new ArgumentException($"{name} needs a value.");
            switch (name)
            {
                case "--data":
                    data = value;
                    break;
                case "--tasks":
                    tasks = Number(name, value);
                    if (tasks is < 1 or > MaxTasks)
                    {
                        throw new ArgumentException($"--tasks must be from 1 to {MaxTasks}.");
                    }

                    break;
                case "--pages":
                    pages = Number(name, value);
                    if (pages is < 0 or > MaxPages)
                    {
                        throw new ArgumentException($"--pages must be from 0 to {MaxPages}.");
                    }

                    break;
                case "--seed":
                    seed = Number(name, value);
                    break;
                default:
                    throw new ArgumentException($"Unknown option {name}.");
            }
        }

        if (string.IsNullOrWhiteSpace(data))
        {
            throw new ArgumentException("--data is required, so the generator never writes to a data directory by accident.");
        }

        return new SampleOptions(Path.GetFullPath(data), tasks, seed, pages);
    }

    private static int Number(string name, string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new ArgumentException($"{name} must be a whole number.");
}
