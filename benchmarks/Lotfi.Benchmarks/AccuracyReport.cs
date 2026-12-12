using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Lotfi.Benchmarks;

/// <summary>
/// Console mode (not a benchmark): the error of each sampled integration scheme measured against
/// <see cref="Integration.Exact"/> over a regular grid of inputs. Prints Markdown tables.
/// </summary>
internal static class AccuracyReport
{
    private static readonly (string Name, Integration Scheme)[] Schemes =
    [
        ("Midpoint(100)", Integration.Midpoint(100)),
        ("Midpoint(1000)", Integration.Midpoint(1000)),
        ("Riemann(101)", Integration.Riemann(101)),
        ("Trapezoid(1001)", Integration.Trapezoid(1001)),
    ];

    public static void Run()
    {
        Console.WriteLine("Accuracy of sampled centroid schemes against Integration.Exact (absolute error in output units).");
        Console.WriteLine();
        Report("Tipper (SPEC 2.1; 101 x 101 grid)", Models.Tipper, [101, 101]);
        Report("Game AI (3 inputs, 2 outputs; 21 x 21 x 21 grid)", Models.GameAi, [21, 21, 21]);
        Report("Controller (49 rules; 61 x 61 grid)", Models.Controller49, [61, 61]);
    }

    private static void Report(string title, Func<Integration?, FuzzySystem> factory, int[] gridSize)
    {
        FuzzySystem exact = factory(Integration.Exact);
        int outputs = exact.Outputs.Count;
        double[][] reference = Evaluate(exact, gridSize);

        Console.WriteLine($"### {title}");
        Console.WriteLine();
        var sb = new StringBuilder();
        sb.AppendLine("| Output (range) | Scheme | Max abs error | Mean abs error | Max error / range |");
        sb.AppendLine("|---|---|---:|---:|---:|");
        foreach ((string name, Integration scheme) in Schemes)
        {
            double[][] values = Evaluate(factory(scheme), gridSize);
            for (int o = 0; o < outputs; o++)
            {
                double max = 0, sum = 0;
                for (int i = 0; i < reference.Length; i++)
                {
                    double err = Math.Abs(values[i][o] - reference[i][o]);
                    max = Math.Max(max, err);
                    sum += err;
                }
                OutputVariable v = exact.Outputs[o];
                double range = v.Max - v.Min;
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"| {v.Name} [{v.Min:G}, {v.Max:G}] | {name} | {max:E2} | {sum / reference.Length:E2} | {max / range:P4} |"));
            }
        }
        Console.WriteLine(sb.ToString());
        Console.WriteLine($"Grid points: {reference.Length}; no NaN results.");
        Console.WriteLine();
    }

    private static double[][] Evaluate(FuzzySystem system, int[] gridSize)
    {
        int n = system.Inputs.Count;
        var results = new List<double[]>();
        var index = new int[n];
        var x = new double[n];
        FuzzyWorkspace ws = system.CreateWorkspace();
        while (true)
        {
            for (int i = 0; i < n; i++)
            {
                InputVariable v = system.Inputs[i];
                x[i] = v.Min + ((v.Max - v.Min) * index[i] / (gridSize[i] - 1));
            }
            var y = new double[system.Outputs.Count];
            system.Evaluate(x, y, ws);
            for (int o = 0; o < y.Length; o++)
            {
                if (double.IsNaN(y[o]))
                {
                    throw new InvalidOperationException("NaN result in the accuracy grid.");
                }
            }
            results.Add(y);

            int d = n - 1;
            while (d >= 0 && ++index[d] == gridSize[d])
            {
                index[d] = 0;
                d--;
            }
            if (d < 0)
            {
                break;
            }
        }
        return results.ToArray();
    }
}
