using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Lotfi.Conformance;

/// <summary>
/// Runs every golden suite, the exact-mode comparison and the brute-force validation, and writes
/// <c>conformance/REPORT.md</c> from the results. Nothing in the report is typed by hand.
/// </summary>
internal static class ReportWriter
{
    private const string Command = "dotnet run --project conformance/generators/Lotfi.GoldenGen -c Release -- report";

    /// <summary>Runs everything and writes the report.</summary>
    /// <param name="data">The conformance folder.</param>
    /// <param name="bruteForceCases">The number of cases per suite validated by brute force (0 = every case).</param>
    /// <param name="log">Progress output.</param>
    /// <returns>Whether every suite passed and every brute-force value agreed.</returns>
    public static bool Write(ConformanceData data, int bruteForceCases, TextWriter log)
    {
        var deviations = data.Deviations();
        var runs = new List<Run>();
        foreach (var name in data.SuiteNames())
        {
            var suite = data.Suite(name);
            var replay = SuiteRunner.Run(data, suite, deviations.For(name));
            var evidence = ExactEvidence.Of(data, replay);
            var brute = evidence?.System is { } exact ? BruteForceValidation.Run(exact, suite, bruteForceCases == 0 ? suite.Cases.Count : bruteForceCases) : null;
            runs.Add(new Run(suite, replay, evidence, brute));
            log.WriteLine(replay.Summary() + (brute is null ? string.Empty : " " + brute.Summary()));
        }

        var report = Render(runs, deviations, data);
        File.WriteAllText(Path.Combine(data.Root, "REPORT.md"), report, new UTF8Encoding(false));
        UpdateReadmes(data.Root, runs, log);
        CopySummary(data.Root, report, log);
        return runs.All(r => r.Replay.Passed && (r.Brute is null || r.Brute.Failures.Count == 0));
    }

    private static string Render(List<Run> runs, DeviationList deviations, ConformanceData data)
    {
        var text = new StringBuilder();
        var version = typeof(FuzzySystem).Assembly.GetName().Version!;
        text.AppendLine("# Lotfi conformance report");
        text.AppendLine();
        text.AppendLine("<!-- Generated from an actual run; do not edit by hand. Regenerate from the repository root with: -->");
        text.AppendLine(CultureInfo.InvariantCulture, $"<!-- {Command} -->");
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"Run on {DateTime.UtcNow:yyyy-MM-dd} (UTC) with Lotfi {version.Major}.{version.Minor}.{version.Build}, {RuntimeInformation.FrameworkDescription}, {RuntimeInformation.OSDescription.Trim()} ({RuntimeInformation.ProcessArchitecture}).");
        var fisTools = runs.Select(r => r.Suite).Where(s => s.ModelFormat == "fis").GroupBy(s => s.Tool).OrderBy(g => ToolOrder(g.Key))
            .Select(g => $"{ToolName(g.Key)} {ToolVersion(g.First())} ({g.Count()} suites)");
        text.AppendLine(CultureInfo.InvariantCulture, $"Command: `{Command}`. Golden files: `conformance/golden/*.json` ({runs.Count} suites); reviewed exclusions: `conformance/deviations.json` ({deviations.Entries.Count} entries). The `.fis` references are {string.Join(" and ", fisTools)}.");
        text.AppendLine();
        text.AppendLine("How to read it: *compatibility mode* replays each tool's golden file with the integration that reproduces that tool (FuzzyLite midpoint, MATLAB and Octave Riemann, scikit-fuzzy trapezoid; `compare: exact` suites with Lotfi's exact mode) and reports the largest |Δ| between Lotfi and the tool over the compared values. *Distance from exact* evaluates the same cases with `Integration.Exact` (exactly integrable Mamdani models only) and reports how far the tool's own numbers are from the exact result, i.e. the tool's discretisation error.");
        text.AppendLine();

        text.AppendLine("## Summary");
        text.AppendLine();
        text.AppendLine("<!-- conformance-summary:begin -->");
        text.AppendLine("| Reference | Version | Suites (passing) | Cases | Values compared | Values excluded | Max \\|Δ\\| vs tool, compatibility mode | Tool vs Lotfi exact, centroid: max / mean \\|Δ\\| | Tool vs Lotfi exact, all defuzzifiers: max / mean \\|Δ\\| |");
        text.AppendLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var tool in runs.GroupBy(r => r.Suite.Tool).OrderBy(g => ToolOrder(g.Key)))
        {
            var exact = tool.Where(r => r.Evidence?.System is not null)
                .SelectMany(r => r.Evidence!.Values.Select(v => (Value: v, Kind: r.Evidence.System!.Outputs[r.Suite.Outputs[v.Output]].Defuzzifier.Kind)))
                .ToList();
            var centroid = exact.Where(x => x.Kind == DefuzzifierKind.Centroid).Select(x => x.Value.Delta).ToList();
            var all = exact.Select(x => x.Value.Delta).ToList();
            var compatibility = tool.Where(r => !r.Suite.CompareExact).Select(r => r.Replay.MaxDelta).DefaultIfEmpty(0).Max();
            text.AppendLine(CultureInfo.InvariantCulture, $"| {ToolName(tool.Key)} | {ToolVersion(tool.First().Suite)} | {tool.Count()} ({tool.Count(r => r.Replay.Passed)}) | {tool.Sum(r => r.Suite.Cases.Count)} | {tool.Sum(r => r.Replay.Compared.Count())} | {tool.Sum(r => r.Replay.Excluded.Count())} | {Numbers.Short(compatibility)} | {MaxMean(centroid)} | {MaxMean(all)} |");
        }

        text.AppendLine("<!-- conformance-summary:end -->");
        text.AppendLine();
        var widths = runs.Where(r => r.Evidence?.System is not null).SelectMany(r => r.Evidence!.System!.Outputs).Select(o => o.Max - o.Min).ToList();
        text.AppendLine(CultureInfo.InvariantCulture, $"Values are case × output pairs. *Excluded* values are selected by the reviewed deviation list below (they are still evaluated, and counted). Distances are absolute, in output units (the output ranges are {widths.Min():0.##} to {widths.Max():0.##} units wide). scikit-fuzzy's four `skfuzzy.control` suites (`compare: exact`) are replayed against Lotfi's exact mode with the tolerances derived from their measured deviation (10⁻⁵ to 0.2), so they count towards the distance from exact, not towards the compatibility mode. The `lotfi` row replays Lotfi's own golden files (exact / automatic integration), which pin the C++ port; it has no distance from exact by construction.");
        text.AppendLine();

        RenderExactBreakdown(text, runs);
        RenderMatlabOctave(text, runs, data);
        RenderDeviations(text, runs, deviations);
        RenderBruteForce(text, runs);
        RenderSuites(text, runs);
        return text.ToString();
    }

    private static void RenderExactBreakdown(StringBuilder text, List<Run> runs)
    {
        text.AppendLine("## Distance of each reference tool from Lotfi's exact result");
        text.AppendLine();
        text.AppendLine("Per tool, sampling scheme, number of points and defuzzifier, over the exactly integrable Mamdani suites (values where the output default applies, where the reference has no value, where the bisector is not unique, or that the deviation list excludes are left out). Centroids are continuous in the aggregated set; bisector and maxima are sample positions and jump near zero-membership gaps and near-equal maxima, which is where the large maxima come from. MATLAB's smallest and largest of maxima take the sample with the smallest or largest absolute x, so on ranges with negative values their distance also measures that definition (Lotfi's exact mode takes the smallest or largest x).");
        text.AppendLine();
        text.AppendLine("| Tool | Scheme | Points | Defuzzifier | Suites | Values | Max \\|tool − exact\\| | Mean \\|tool − exact\\| |");
        text.AppendLine("|---|---|---|---|---|---|---|---|");
        var rows = runs.Where(r => r.Evidence?.System is not null)
            .SelectMany(r => r.Evidence!.Values.Select(v => (Run: r, Value: v, Kind: r.Evidence.System!.Outputs[r.Suite.Outputs[v.Output]].Defuzzifier.Kind)))
            .GroupBy(x => (x.Run.Suite.Tool, Scheme: Scheme(x.Run.Suite), Points: Points(x.Run.Suite), x.Kind))
            .OrderBy(g => ToolOrder(g.Key.Tool)).ThenBy(g => g.Key.Scheme, StringComparer.Ordinal).ThenBy(g => g.Key.Points, StringComparer.Ordinal).ThenBy(g => g.Key.Kind);
        foreach (var group in rows)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"| {ToolName(group.Key.Tool)} | {group.Key.Scheme} | {group.Key.Points} | {group.Key.Kind} | {group.Select(x => x.Run.Suite.Name).Distinct().Count()} | {group.Count()} | {Numbers.Short(group.Max(x => x.Value.Delta))} | {Numbers.Short(group.Average(x => x.Value.Delta))} |");
        }

        text.AppendLine();
        var none = runs.Where(r => r.Evidence?.NotApplicable is { } reason && !reason.StartsWith("not an integral", StringComparison.Ordinal)).ToList();
        if (none.Count > 0)
        {
            text.AppendLine("Mamdani suites without an exact comparison (their model is not exactly integrable): " + string.Join("; ", none.Select(r => $"`{r.Suite.Name}` ({ShortReason(r.Evidence!.NotApplicable!)})")) + ".");
            text.AppendLine();
        }
    }

    /// <summary>
    /// The matlab-* suites named like an octave-* suite evaluate the same model on the same inputs (plus inputs outside
    /// the ranges); this compares the two tools' golden values directly, matched by input vector.
    /// </summary>
    private static void RenderMatlabOctave(StringBuilder text, List<Run> runs, ConformanceData data)
    {
        var names = data.SuiteNames();
        var pairs = runs.Select(r => r.Suite).Where(s => s.Tool == Matlab && s.Name.StartsWith("matlab-", StringComparison.Ordinal))
            .Select(s => (Matlab: s, Octave: string.Concat("octave-", s.Name.AsSpan("matlab-".Length))))
            .Where(p => names.Contains(p.Octave, StringComparer.Ordinal))
            .Select(p => (p.Matlab, Octave: data.Suite(p.Octave)))
            .ToList();
        if (pairs.Count == 0)
        {
            return;
        }

        text.AppendLine("## MATLAB and the Octave toolkit, value by value");
        text.AppendLine();
        text.AppendLine("Each `matlab-*` suite named like an `octave-*` suite runs the same model on the same inputs (plus inputs outside the ranges, which Octave's `evalfis` refuses). Values are matched by input vector and compared at the suite's tolerance (the Octave bisector index is converted to x). This compares the two tools with each other; Lotfi is not involved.");
        text.AppendLine();
        text.AppendLine("| MATLAB suite | Octave suite | Shared values | Agree | Differ | Octave error | Max \\|Δ\\| where they agree | Max \\|Δ\\| where they differ |");
        text.AppendLine("|---|---|---|---|---|---|---|---|");
        var totals = new int[4];
        foreach (var (matlab, octave) in pairs)
        {
            var byInputs = matlab.Cases.ToDictionary(c => string.Join(" ", c.In.Select(Numbers.Full)), StringComparer.Ordinal);
            int shared = 0, agree = 0, differ = 0, errors = 0;
            double agreeMax = 0, differMax = 0;
            foreach (var oc in octave.Cases)
            {
                if (!byInputs.TryGetValue(string.Join(" ", oc.In.Select(Numbers.Full)), out var mc))
                {
                    continue;
                }

                for (var o = 0; o < octave.Outputs.Count; o++)
                {
                    shared++;
                    if (oc.Tag == "error")
                    {
                        errors++;
                        continue;
                    }

                    var m = GoldenSuite.Expected(mc, IndexOf(matlab.Outputs, octave.Outputs[o]));
                    var delta = GoldenSuite.Difference(GoldenSuite.Expected(oc, o), m);
                    if (delta <= matlab.Bound(m))
                    {
                        agree++;
                        agreeMax = Math.Max(agreeMax, delta);
                    }
                    else
                    {
                        differ++;
                        differMax = Math.Max(differMax, delta);
                    }
                }
            }

            totals[0] += shared;
            totals[1] += agree;
            totals[2] += differ;
            totals[3] += errors;
            text.AppendLine(CultureInfo.InvariantCulture, $"| `{matlab.Name}` | `{octave.Name}` | {shared} | {agree} | {differ} | {errors} | {Numbers.Short(agreeMax)} | {(differ == 0 ? "–" : Numbers.Short(differMax))} |");
        }

        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"Totals: {pairs.Count} suite pairs, {totals[0]} shared values: {totals[1]} agree, {totals[2]} differ, {totals[3]} are Octave errors (no rule fired in a Sugeno system; MATLAB returns the middle of the output range). `conformance/NOTES.md` explains the differences.");
        text.AppendLine();

        static int IndexOf(IReadOnlyList<string> names, string name)
        {
            for (var i = 0; i < names.Count; i++)
            {
                if (names[i] == name)
                {
                    return i;
                }
            }

            throw new InvalidDataException($"No output named '{name}'.");
        }
    }

    private static void RenderDeviations(StringBuilder text, List<Run> runs, DeviationList deviations)
    {
        text.AppendLine("## Excluded values (conformance/deviations.json)");
        text.AppendLine();
        text.AppendLine("Each entry selects values of one suite by a case predicate; they are evaluated and counted but not asserted. *Differ* counts the excluded values that are actually outside the suite's tolerance (the rest happen to agree).");
        text.AppendLine();
        text.AppendLine("| Entry | Suite | Kind | Predicate | Excluded | Differ | Reason |");
        text.AppendLine("|---|---|---|---|---|---|---|");
        var summaries = runs.SelectMany(r => r.Replay.ExclusionSummary()).ToDictionary(s => s.Deviation.Id, StringComparer.Ordinal);
        foreach (var entry in deviations.Entries)
        {
            var (_, excluded, differing) = summaries[entry.Id];
            text.AppendLine(CultureInfo.InvariantCulture, $"| `{entry.Id}` | `{entry.Suite}` | {entry.Kind} | {Predicate(entry)} | {excluded} | {differing} | {Escape(entry.Reason)} |");
        }

        text.AppendLine();
        text.AppendLine("Totals by kind: " + string.Join(", ", deviations.Entries.GroupBy(e => e.Kind).Select(g => $"{g.Key} {g.Count()} entries / {g.Sum(e => summaries[e.Id].Excluded)} values")) + ".");
        text.AppendLine();
    }

    private static void RenderBruteForce(StringBuilder text, List<Run> runs)
    {
        var validated = runs.Where(r => r.Brute is not null).ToList();
        var values = validated.SelectMany(r => r.Brute!.Values).ToList();
        text.AppendLine("## Exact mode against brute-force integration");
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"Lotfi's exact results for every exactly integrable Mamdani suite were recomputed by an independent brute-force evaluator (`tests/Lotfi.Conformance.Tests/Harness/BruteForce.cs`: own antecedent evaluation, own implication/aggregation formulas, {BruteForce.Samples:N0} midpoint samples per output with compensated sums; it shares no code with Lotfi's pipelines or sampling schemes). {validated.Count} suites, {values.Select(v => (v.Case, v.Output)).Count()} values, {values.Count(v => double.IsNaN(v.Reference))} of them \"no rule fired\" (both sides use the output default).");
        text.AppendLine();
        text.AppendLine("| Defuzzifier | Values | Max \\|exact − brute force\\| | Max where no segment is narrower than h | Bound (h = range / samples) | Failures |");
        text.AppendLine("|---|---|---|---|---|---|");
        foreach (var group in values.Where(v => !double.IsNaN(v.Reference)).GroupBy(v => v.Kind).OrderBy(g => g.Key))
        {
            var bound = group.Key == DefuzzifierKind.Bisector ? "0.05 h" : "10⁻³ h";
            var widened = group.Count(v => v.Allowance > 0);
            if (widened > 0)
            {
                bound += string.Create(CultureInfo.InvariantCulture, $" (+ sub-cell allowance for {widened})");
            }

            var resolved = group.Where(v => v.Allowance == 0).Select(v => v.Delta).DefaultIfEmpty(0).Max();
            text.AppendLine(CultureInfo.InvariantCulture, $"| {group.Key} | {group.Count()} | {Numbers.Short(group.Max(v => v.Delta))} | {Numbers.Short(resolved)} | {bound} | {group.Count(v => !(v.Delta <= v.Bound))} |");
        }

        text.AppendLine();
        text.AppendLine("The brute-force maxima start from the samples near the top and are refined by bisection on the aggregated membership function (plateau ends, jumps and isolated peaks to rounding precision); centroid and bisector are pure midpoint-rule integrals. A midpoint sample cannot see a segment narrower than one cell (a full-height ramp under a clip at an activation of 10⁻⁸); for a set with such segments the bound adds their mass times the largest shift it can cause (`BruteForceValidation.SubCellAllowance`).");
        text.AppendLine();
        var failures = validated.SelectMany(r => r.Brute!.Failures.Select(f => (r.Suite, Value: f))).ToList();
        if (failures.Count > 0)
        {
            text.AppendLine("Values outside the bound:");
            text.AppendLine();
            text.AppendLine("| Suite | Case | Inputs | Output | Exact | Brute force | \\|Δ\\| |");
            text.AppendLine("|---|---|---|---|---|---|---|");
            foreach (var (suite, value) in failures)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"| `{suite.Name}` | #{value.Case.Index} | {string.Join(", ", value.Case.In.Select(Numbers.Full))} | {value.Output} ({value.Kind}) | {Numbers.Full(value.Exact)} | {Numbers.Full(value.Reference)} | {Numbers.Short(value.Delta)} |");
            }

            text.AppendLine();
        }
    }

    private static void RenderSuites(StringBuilder text, List<Run> runs)
    {
        text.AppendLine("## Every suite");
        text.AppendLine();
        text.AppendLine("| Suite | Reference | Integration | Tolerance | Cases | Compared | Excluded | Max \\|Δ\\| | Distance from exact (max / mean) | Result |");
        text.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        foreach (var run in runs.OrderBy(r => ToolOrder(r.Suite.Tool)).ThenBy(r => r.Suite.Name, StringComparer.Ordinal))
        {
            var suite = run.Suite;
            var integration = suite.CompareExact ? $"exact (vs {suite.IntegrationKind} {suite.Resolution})" : suite.Resolution is { } n && n > 0 ? $"{suite.IntegrationKind} {n}" : suite.IntegrationKind;
            var exact = !suite.IsLotfi && run.Evidence is { System: not null } e ? $"{Numbers.Short(e.MaxDelta)} / {Numbers.Short(e.MeanDelta)}" : "–";
            var tolerance = Numbers.Short(suite.Tolerance) + (suite.RelativeTolerance ? " rel." : string.Empty);
            text.AppendLine(CultureInfo.InvariantCulture, $"| `{suite.Name}` | {suite.Tool} {suite.ToolVersion} | {integration} | {tolerance} | {suite.Cases.Count} | {run.Replay.Compared.Count()} | {run.Replay.Excluded.Count()} | {Numbers.Short(run.Replay.MaxDelta)} | {exact} | {(run.Replay.Passed ? "pass" : "**FAIL**")} |");
        }

        text.AppendLine();
    }

    private static string Predicate(Deviation entry)
    {
        var parts = new List<string>();
        if (entry.Tag is not null)
        {
            parts.Add($"tag = {entry.Tag}");
        }

        if (entry.Condition is not null)
        {
            parts.Add($"`{entry.Condition}`");
        }

        if (entry.Range is not null)
        {
            parts.AddRange(entry.Range.Select(r => $"{Bound(r.Value.Lo)} ≤ {r.Key} ≤ {Bound(r.Value.Hi)}"));
        }

        if (entry.Inputs is not null)
        {
            parts.Add($"{entry.Inputs.Length} listed input vectors");
        }

        if (entry.Outputs is not null)
        {
            parts.Add("outputs " + string.Join(", ", entry.Outputs));
        }

        return string.Join("; ", parts);

        static string Bound(double value) => double.IsInfinity(value) ? (value < 0 ? "−∞" : "∞") : value.ToString("R", CultureInfo.InvariantCulture);
    }

    private static string Scheme(GoldenSuite suite) => suite.CompareExact ? "skfuzzy.control (upsampled)" : suite.IntegrationKind;

    private static string Points(GoldenSuite suite) =>
        suite.Resolution is { } n ? n.ToString(CultureInfo.InvariantCulture)
        : string.Join("/", suite.PerOutputResolution.Values.Select(v => v.ToString(CultureInfo.InvariantCulture)));

    private const string Matlab = "matlab-fuzzy-logic-toolbox";

    private static int ToolOrder(string tool) => tool switch
    {
        "pyfuzzylite" => 0,
        "scikit-fuzzy" => 1,
        Matlab => 2,
        "octave-fuzzy-logic-toolkit" => 3,
        _ => 4,
    };

    private static string ToolName(string tool) => tool switch
    {
        "pyfuzzylite" => "pyfuzzylite (FuzzyLite)",
        "scikit-fuzzy" => "scikit-fuzzy",
        Matlab => "MATLAB Fuzzy Logic Toolbox",
        "octave-fuzzy-logic-toolkit" => "Octave fuzzy-logic-toolkit (MATLAB-compatible API)",
        "lotfi" => "Lotfi C# reference (`lotfi-*`, pins the C++ port)",
        _ => tool,
    };

    private static string ToolVersion(GoldenSuite suite) => suite.Tool switch
    {
        "octave-fuzzy-logic-toolkit" when suite.Environment is { } environment => $"{suite.ToolVersion} on {environment.Split(" (")[0]}",
        Matlab => $"{suite.ToolVersion} on MATLAB {MatlabRelease(suite)}",
        _ => suite.ToolVersion,
    };

    /// <summary>The release of a MATLAB suite, e.g. <c>R2026b Update 1</c> from <c>MATLAB 26.2.0.3433840 (R2026b) Update 1</c>.</summary>
    private static string MatlabRelease(GoldenSuite suite)
    {
        var environment = suite.Environment ?? string.Empty;
        var open = environment.IndexOf('(', StringComparison.Ordinal);
        var close = environment.IndexOf(')', StringComparison.Ordinal);
        return open >= 0 && close > open ? string.Concat(environment.AsSpan(open + 1, close - open - 1), environment.AsSpan(close + 1)) : environment;
    }

    /// <summary>The name and version of a tool as the README tables show it.</summary>
    private static string ReadmeToolName(GoldenSuite suite) => suite.Tool switch
    {
        "pyfuzzylite" => $"pyfuzzylite {suite.ToolVersion} (FuzzyLite)",
        "scikit-fuzzy" => $"scikit-fuzzy {suite.ToolVersion}",
        Matlab => $"MATLAB {MatlabRelease(suite)}, Fuzzy Logic Toolbox {suite.ToolVersion}",
        "octave-fuzzy-logic-toolkit" => $"Octave fuzzy-logic-toolkit {suite.ToolVersion}",
        _ => $"{suite.Tool} {suite.ToolVersion}",
    };

    /// <summary>
    /// Copies the summary table (between the <c>conformance-summary</c> markers) into docs/conformance.md, which shows
    /// the same table between the same markers.
    /// </summary>
    private static void CopySummary(string conformanceRoot, string report, TextWriter log)
    {
        const string Begin = "<!-- conformance-summary:begin -->", End = "<!-- conformance-summary:end -->";
        var path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(conformanceRoot))!, "docs", "conformance.md");
        if (!File.Exists(path))
        {
            return;
        }

        var text = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
        int from = text.IndexOf(Begin, StringComparison.Ordinal), to = text.IndexOf(End, StringComparison.Ordinal);
        int source = report.IndexOf(Begin, StringComparison.Ordinal), sourceEnd = report.IndexOf(End, StringComparison.Ordinal);
        if (from < 0 || to < from || source < 0 || sourceEnd < source)
        {
            log.WriteLine("docs/conformance.md: no conformance-summary markers; not updated.");
            return;
        }

        var block = report.Substring(source, sourceEnd - source).Replace("\r\n", "\n", StringComparison.Ordinal);
        File.WriteAllText(path, string.Concat(text.AsSpan(0, from), block, text.AsSpan(to)), new UTF8Encoding(false));
        log.WriteLine("docs/conformance.md: summary table copied.");
    }

    /// <summary>
    /// Rewrites the table between the <c>conformance-summary-readme</c> markers of README.md and README.pl.md in the
    /// folder above the conformance folder (when they exist): per reference tool, the values compared and the largest
    /// |Δ| in compatibility mode.
    /// </summary>
    private static void UpdateReadmes(string conformanceRoot, List<Run> runs, TextWriter log)
    {
        var rows = runs.Where(r => !r.Suite.IsLotfi).GroupBy(r => r.Suite.Tool).OrderBy(g => ToolOrder(g.Key))
            .Select(g => (Name: ReadmeToolName(g.First().Suite), Compared: g.Sum(r => r.Replay.Compared.Count()),
                Max: g.Where(r => !r.Suite.CompareExact).Select(r => r.Replay.MaxDelta).DefaultIfEmpty(0).Max()))
            .ToList();
        var polish = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        polish.NumberGroupSeparator = " ";
        var readmes = new (string File, string Header, IFormatProvider Format)[]
        {
            ("README.md", "| Reference tool | Values compared | Max difference |", CultureInfo.InvariantCulture),
            ("README.pl.md", "| Narzędzie referencyjne | Porównane wartości | Maks. różnica |", polish),
        };
        foreach (var (file, header, format) in readmes)
        {
            var path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(conformanceRoot))!, file);
            if (!File.Exists(path))
            {
                continue;
            }

            var lines = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').ToList();
            var begin = lines.FindIndex(l => l.StartsWith("<!-- conformance-summary-readme:begin", StringComparison.Ordinal));
            var end = lines.FindIndex(l => l.StartsWith("<!-- conformance-summary-readme:end", StringComparison.Ordinal));
            if (begin < 0 || end <= begin)
            {
                log.WriteLine($"{file}: no conformance-summary-readme markers; not updated.");
                continue;
            }

            var table = new List<string> { header, "|---|---:|---:|" };
            table.AddRange(rows.Select(r => string.Format(format, "| {0} | {1:N0} | {2} |", r.Name, r.Compared, Numbers.Short(r.Max))));
            lines.RemoveRange(begin + 1, end - begin - 1);
            lines.InsertRange(begin + 1, table);
            File.WriteAllText(path, string.Join("\n", lines), new UTF8Encoding(false));
            log.WriteLine($"{file}: summary table updated.");
        }
    }

    private static string ShortReason(string reason)
    {
        var colon = reason.IndexOf(": Output", StringComparison.Ordinal);
        var text = colon >= 0 ? reason.Substring(colon + 2) : reason;
        var but = text.IndexOf(", but ", StringComparison.Ordinal);
        if (but >= 0)
        {
            text = text.Substring(but + 6);
        }

        var cut = text.IndexOf(" (", StringComparison.Ordinal);
        return (cut >= 0 ? text.Substring(0, cut) : text).TrimEnd('.', ';');
    }

    private static string Escape(string text) => text.Replace("|", "\\|", StringComparison.Ordinal);

    private static string MaxMean(List<double> deltas) =>
        deltas.Count == 0 ? "n/a" : $"{Numbers.Short(deltas.Max())} / {Numbers.Short(deltas.Average())}";

    private sealed record Run(GoldenSuite Suite, SuiteResult Replay, ExactEvidence? Evidence, BruteForceValidation? Brute);
}
