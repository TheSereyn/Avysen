using System.Globalization;

namespace Avysen.SampleData;

/// <summary>What to generate and where, from the command line.</summary>
internal sealed record SampleOptions(string DataDirectory, int Tasks, int Seed)
{
    public const int DefaultTasks = 500;
    public const int DefaultSeed = 1;

    /// <summary>The full performance dataset's task count, from docs/product.md.</summary>
    public const int MaxTasks = 10_000;

    public const string Usage = """
        Fills an empty Avysen data directory with synthetic areas, tasks and captures.

        Usage: dotnet run --project tools/Avysen.SampleData -- --data <directory> [--tasks <count>] [--seed <number>]

          --data   The data directory to fill. It is created if needed; its database must hold no areas, tasks or captures.
          --tasks  How many tasks, subtasks included, from 1 to 10000. Default 500.
          --seed   Seed for the random choices. The same seed and day give the same data. Default 1.
        """;

    /// <summary>Reads the arguments.</summary>
    /// <exception cref="ArgumentException">An argument is missing, unknown or out of range; the message says which.</exception>
    public static SampleOptions Parse(IReadOnlyList<string> args)
    {
        string? data = null;
        var tasks = DefaultTasks;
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

        return new SampleOptions(Path.GetFullPath(data), tasks, seed);
    }

    private static int Number(string name, string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new ArgumentException($"{name} must be a whole number.");
}
