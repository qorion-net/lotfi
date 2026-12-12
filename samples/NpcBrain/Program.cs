#nullable enable

// The Unity NPC Brain sample, headless.
//
//   dotnet run --project samples/NpcBrain                          timeline of a run (seed 3, 60 s)
//   dotnet run --project samples/NpcBrain -- --explain 12.5        the full Explain report at t = 12.5 s
//
// The simulation files and npc-brain.fll are linked from unity/net.qorion.lotfi/Samples~/NpcBrain, so this program runs
// exactly what the Unity scene runs. Output is deterministic and culture-invariant. See README.md for every option.

using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Lotfi.Samples.NpcBrain;

internal static class Program
{
    private static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        Options options;
        try
        {
            options = Options.Parse(args);
        }
        catch (FormatException exception)
        {
            Console.Error.WriteLine(exception.Message);
            Console.Error.WriteLine();
            Console.Error.WriteLine(Options.Usage);
            return 2;
        }

        if (options.Help)
        {
            Console.WriteLine(Options.Usage);
            return 0;
        }

        var brain = Brain.Load(options.BrainPath);

        if (options.ExplainAt is { } time)
        {
            var recording = Recording.Run(brain, options.Seed, Math.Max(time, 0) + 0.1);
            Console.Write(Timeline.Explain(recording, time));
            return 0;
        }

        var run = Recording.Run(brain, options.Seed, options.Seconds);
        if (options.CsvPath is { } csv)
        {
            File.WriteAllText(csv, Timeline.Csv(run), new UTF8Encoding(false));
            Console.WriteLine($"Wrote {run.Snapshots.Count} steps to {csv}");
            return 0;
        }

        Console.Write(Timeline.Report(run));
        return 0;
    }
}

/// <summary>The command line.</summary>
internal sealed class Options
{
    public const string Usage = """
        Lotfi NPC brain, headless: the Unity sample's simulation and npc-brain.fll, run from the console.

        Usage: dotnet run --project samples/NpcBrain -- [options]

          (no option)            timeline of the run: phase changes, inputs -> outputs, a strip chart and a summary
          --seed <n>             the seed of the run (default 3, as in the Unity demo)
          --seconds <s>          how long to simulate for the timeline (default 60)
          --explain <t>          the full Explain report of the decision at t seconds
          --csv <file>           every step (inputs, outputs, positions, events) as CSV
          --brain <file.fll>     use another brain with the same variables
          --help                 this text
        """;

    public bool Help { get; private set; }

    public int Seed { get; private set; } = 3;

    public double Seconds { get; private set; } = 60;

    public double? ExplainAt { get; private set; }

    public string? CsvPath { get; private set; }

    public string? BrainPath { get; private set; }

    public static Options Parse(string[] args)
    {
        var options = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            var name = args[i];
            string Value() => i + 1 < args.Length ? args[++i] : throw new FormatException($"{name} needs a value.");
            double Number() => double.TryParse(Value(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)
                ? v
                : throw new FormatException($"{name} needs a number, such as 12.5.");
            switch (name)
            {
                case "--help" or "-h" or "-?":
                    options.Help = true;
                    break;
                case "--seed":
                    options.Seed = int.TryParse(Value(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed) ? seed : throw new FormatException("--seed needs an integer.");
                    break;
                case "--seconds":
                    options.Seconds = Number();
                    if (!(options.Seconds > 0 && options.Seconds <= 3600))
                    {
                        throw new FormatException("--seconds must be in (0, 3600].");
                    }

                    break;
                case "--explain":
                    options.ExplainAt = Number();
                    break;
                case "--csv":
                    options.CsvPath = Value();
                    break;
                case "--brain":
                    options.BrainPath = Value();
                    break;
                default:
                    throw new FormatException($"Unknown option '{name}'.");
            }
        }

        return options;
    }
}
