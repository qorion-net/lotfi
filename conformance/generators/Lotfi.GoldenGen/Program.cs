using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Lotfi.Conformance;

/// <summary>
/// Conformance tooling. Run from the repository root:
/// <code>
/// dotnet run --project conformance/generators/Lotfi.GoldenGen -c Release -- golden   # writes conformance/golden/lotfi-*.json
/// dotnet run --project conformance/generators/Lotfi.GoldenGen -c Release -- report   # writes conformance/REPORT.md
/// dotnet run --project conformance/generators/Lotfi.GoldenGen -c Release -- fis-export   # writes conformance/models/written-by-lotfi/*.fis
/// dotnet run --project conformance/generators/Lotfi.GoldenGen -c Release -- fll-write    # writes conformance/models/written-by-lotfi-fll/
/// </code>
/// Options: <c>--root &lt;conformance folder&gt;</c> (default: the folder this tool was built from);
/// <c>--brute-force-cases &lt;n&gt;</c> for <c>report</c> (default 0 = every case of every exactly integrable suite).
/// </summary>
internal static class Program
{
    public static int Main(string[] args)
    {
        var root = Option(args, "--root") ?? typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "ConformanceSource").Value!;
        var data = new ConformanceData(root);
        switch (args.FirstOrDefault())
        {
            case "golden":
                LotfiGoldens.Write(data, Console.Out);
                return 0;
            case "report":
                var cases = int.Parse(Option(args, "--brute-force-cases") ?? "0", NumberStyles.None, CultureInfo.InvariantCulture);
                var passed = ReportWriter.Write(data, cases, Console.Out);
                Console.WriteLine(passed ? "REPORT.md written; every suite passed." : "REPORT.md written; SOME SUITES FAILED (see the report).");
                return passed ? 0 : 1;
            case "fis-export":
                WriteFisExports(root);
                return 0;
            case "fll-write":
                return WriteFllReferences(root);
            default:
                Console.Error.WriteLine("usage: Lotfi.GoldenGen golden|report|fis-export|fll-write [--root <conformance folder>] [--brute-force-cases <n>]");
                return 2;
        }
    }

    /// <summary>The folder (under <c>models/</c>) that holds what the C# writer makes of every <c>.fll</c> model.</summary>
    private const string FllWrittenFolder = "written-by-lotfi-fll";

    /// <summary>
    /// Reads every <c>.fll</c> model under <c>models/</c> (and the NPC brain of the Unity sample) with the default read
    /// options and writes what <see cref="FuzzySystem.ToFll"/> produces into <c>models/written-by-lotfi-fll/</c>, mirroring
    /// the folders, plus <c>index.txt</c> (<c>written-file source-file</c>, both relative, one pair per line). The C++
    /// document writer must produce the same text byte for byte (cpp/tests/document_tests.cpp). A model the C# library
    /// cannot read or write is listed as <c>excluded source-file reason</c> instead.
    /// </summary>
    private static int WriteFllReferences(string root)
    {
        var models = Path.Combine(root, "models");
        var output = Path.Combine(models, FllWrittenFolder);
        if (Directory.Exists(output))
        {
            Directory.Delete(output, recursive: true);
        }

        var sources = Directory.EnumerateFiles(models, "*.fll", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(path => !path.StartsWith($"models/{FllWrittenFolder}/", StringComparison.Ordinal))
            .Select(path => (Source: path, Written: path.Substring("models/".Length)))
            .Append((Source: "../unity/net.qorion.lotfi/Samples~/NpcBrain/Resources/npc-brain.fll", Written: "unity-sample/npc-brain.fll"))
            .OrderBy(entry => entry.Written, StringComparer.Ordinal)
            .ToList();

        var utf8 = new UTF8Encoding(false);
        var index = new StringBuilder();
        foreach (var (source, written) in sources)
        {
            string text;
            try
            {
                text = FuzzySystem.FromFll(File.ReadAllText(Path.Combine(root, source.Replace('/', Path.DirectorySeparatorChar)))).ToFll();
            }
            catch (FuzzyException exception)
            {
                index.Append("excluded ").Append(source).Append(' ').Append(exception.Message.ReplaceLineEndings(" ")).Append('\n');
                Console.WriteLine($"excluded {source}: {exception.Message}");
                continue;
            }

            var target = Path.Combine(output, written.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, text, utf8);
            index.Append(written).Append(' ').Append(source).Append('\n');
            Console.WriteLine($"models/{FllWrittenFolder}/{written}");
        }

        // Numbers the models do not cover (subnormals, 15 to 17 significant digits, both exponent thresholds of the
        // shortest round-trip format, -0), written by the C# writer from a system built in code.
        const string numbers = "synthetic/numbers.fll";
        var target2 = Path.Combine(output, numbers.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(target2)!);
        File.WriteAllText(target2, NumbersSystem().ToFll(), utf8);
        index.Append(numbers).Append(" generated\n");
        Console.WriteLine($"models/{FllWrittenFolder}/{numbers}");

        File.WriteAllText(Path.Combine(output, "index.txt"), index.ToString(), utf8);
        return 0;
    }

    /// <summary>A system whose only purpose is to carry awkward numbers through the writer.</summary>
    private static FuzzySystem NumbersSystem()
    {
        double[] xs =
        [
            -double.MaxValue, -1e300, -1.2345678901234568E+20, -1e16, -1e15, -999999999999999.9, -123456789012345.67, -1e14, -0.1,
            -0.0001, -1e-5, -double.Epsilon, -0.0, 0.0, double.Epsilon, 1.5e-323, 2.2250738585072009E-308, 2.2250738585072014E-308, 1e-7,
            1.0000000000000002e-5, 0.0001, 0.00012345678901234567, 0.1, 0.1 + 0.2, 1.0 / 3.0, 2.0 / 3.0, 1.0, 1.0000000000000002, 1.5, 100,
            123456.789, 99999999999999.98, 1e14, 123456789012345.6, 999999999999999.9, 1e15, 1234567890123456.7, 9007199254740993.0, 1e16,
            1e21, 1.2345678901234567e+300, double.MaxValue,
        ];
        double[] ys = [0, 1, 0.5, 1e-300, double.Epsilon, 0.1 + 0.2, 2.5e-5, 12345678.9, 1e15, 1e16, 0.001, 7e-310];
        var points = xs.Select((x, i) => (x, ys[i % ys.Length])).ToArray();
        return FuzzySystem.Mamdani()
            .Named("numbers")
            .Input("x", -1e305, 1.5e305, v => v.OutOfRange(OutOfRangePolicy.Throw).Term("d", new Lotfi.Membership.Discrete(points, 0.75)))
            .Input("z", -0.0, 5e-324, v => v.OutOfRange(OutOfRangePolicy.Allow).Term("g", MembershipFunction.Gaussian(1e-5, 2.5e-7, 0.999999999999)))
            .Output("y", -1e-320, 1e21, v => v.Term("t", MembershipFunction.Triangle(0, 0.5, 1e20, 1e-3))
                .Default(0.1 + 0.2).ClampToRange().Defuzzifier(Defuzzifier.Centroid(Integration.Midpoint(777))))
            .Output("w", 0, 1, v => v.Term("u", MembershipFunction.Trapezoid(double.NegativeInfinity, 0, 0.25, 0.5))
                .Default(double.NaN).Aggregation(SNorm.BoundedSum).Defuzzifier(Defuzzifier.MeanOfMaxima(Integration.Exact)))
            .Output("v", 0, 1, v => v.Term("s", MembershipFunction.Bell(0.5, 0.25, 2))
                .Default(-0.0).Aggregation(SNorm.AlgebraicSum).Defuzzifier(Defuzzifier.Bisector(Integration.Auto)))
            .Implication(TNorm.AlgebraicProduct)
            .Rule("if x is d and z is not g then y is t with 0.123456789012345678")
            .Rule("if x is very d or (z is g and x is d) then w is u and v is s with 5e-324")
            .Rule("if ((x is d or z is g) and (z is somewhat g or x is not d)) or x is d and (z is g and x is extremely d) then v is s")
            .Build();
    }

    /// <summary>Writes the systems of <see cref="FisExports"/> (UTF-8 without BOM, LF), for MATLAB to read.</summary>
    private static void WriteFisExports(string root)
    {
        var folder = Path.Combine(root, FisExports.Folder.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(folder);
        foreach (var (name, system) in FisExports.All())
        {
            File.WriteAllText(Path.Combine(root, FisExports.PathOf(name).Replace('/', Path.DirectorySeparatorChar)), FisExports.Text(system), new UTF8Encoding(false));
            Console.WriteLine($"{FisExports.PathOf(name)}");
        }
    }

    private static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
