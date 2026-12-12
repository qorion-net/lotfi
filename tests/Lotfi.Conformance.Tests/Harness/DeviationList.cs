using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Lotfi.Conformance;

/// <summary>
/// The reviewed list of reference-tool behaviours that Lotfi deliberately does not reproduce
/// (<c>conformance/deviations.json</c>). Each entry names one suite, a case predicate and a one-line justification;
/// the values it selects are evaluated and reported, but not asserted. Predicates (all given ones must hold):
/// <list type="bullet">
/// <item><c>tag</c>: the case tag equals this string.</item>
/// <item><c>inputs</c>: the case inputs equal one of these vectors exactly.</item>
/// <item><c>range</c>: for each named input, <c>lo ≤ value ≤ hi</c> (<c>null</c> = unbounded).</item>
/// <item><c>outputs</c>: only these outputs of a matching case are excluded (default: every output).</item>
/// <item><c>condition</c>: a named property of the evaluation, computed from the model (see <see cref="Conditions"/>).</item>
/// </list>
/// </summary>
internal sealed class DeviationList
{
    /// <summary>The named conditions an entry may use, with their meaning.</summary>
    public static readonly IReadOnlyDictionary<string, string> Conditions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["sameTermFiredTwice"] = "two or more rules with a positive activation conclude the same term of the output",
        ["noRuleFired"] = "no rule that concludes the output has a positive activation",
        ["singlePropositionPartial"] = "a rule that concludes the output has a single-proposition antecedent whose degree is strictly between 0 and 1",
        ["skfuzzyBisectorAfterGap"] = "on the sampled polygon, the segment in which scikit-fuzzy's bisector lands directly follows a zero-area segment while the area before it is positive",
        ["bisectorNotUnique"] = "half of the aggregated set's area lies left of a zero-membership interval of positive length (relative tolerance 1e-9), so every point of that interval bisects the area",
        ["ruleWithoutOutputFired"] = "a rule that does not conclude the output (consequent index 0 in a .fis file) has a positive activation",
    };

    /// <summary>The kinds of deviation, with their meaning.</summary>
    public static readonly IReadOnlyDictionary<string, string> Kinds = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["tool-bug"] = "the reference tool computes a wrong value",
        ["tool-error"] = "the reference tool raises an error where Lotfi returns a value",
        ["tool-semantics"] = "a definition specific to the reference tool (version) that Lotfi deliberately does not adopt",
    };

    private DeviationList(IReadOnlyList<Deviation> entries) => Entries = entries;

    /// <summary>The entries, in file order.</summary>
    public IReadOnlyList<Deviation> Entries { get; }

    /// <summary>Reads and validates the list.</summary>
    /// <param name="file">The path of <c>deviations.json</c>.</param>
    /// <returns>The list.</returns>
    public static DeviationList Load(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        var entries = new List<Deviation>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in document.RootElement.GetProperty("deviations").EnumerateArray())
        {
            var known = new[] { "id", "suite", "tag", "inputs", "range", "outputs", "condition", "kind", "reason" };
            foreach (var property in item.EnumerateObject().Where(p => !known.Contains(p.Name)))
            {
                throw new InvalidDataException($"{file}: unknown property '{property.Name}' in a deviation entry.");
            }

            var entry = new Deviation(
                Id: Required(item, "id", file),
                Suite: Required(item, "suite", file),
                Tag: Optional(item, "tag"),
                Inputs: item.TryGetProperty("inputs", out var inputs) ? inputs.EnumerateArray().Select(v => v.EnumerateArray().Select(e => e.GetDouble()).ToArray()).ToArray() : null,
                Range: item.TryGetProperty("range", out var range) ? range.EnumerateObject().ToDictionary(p => p.Name, p => Bounds(p.Value), StringComparer.Ordinal) : null,
                Outputs: item.TryGetProperty("outputs", out var outputs) ? outputs.EnumerateArray().Select(e => e.GetString()!).ToArray() : null,
                Condition: Optional(item, "condition"),
                Kind: Required(item, "kind", file),
                Reason: Required(item, "reason", file));
            if (!ids.Add(entry.Id))
            {
                throw new InvalidDataException($"{file}: the deviation id '{entry.Id}' is used twice.");
            }

            if (entry.Condition is not null && !Conditions.ContainsKey(entry.Condition))
            {
                throw new InvalidDataException($"{file}: deviation '{entry.Id}' uses the unknown condition '{entry.Condition}' (known: {string.Join(", ", Conditions.Keys)}).");
            }

            if (!Kinds.ContainsKey(entry.Kind))
            {
                throw new InvalidDataException($"{file}: deviation '{entry.Id}' has kind '{entry.Kind}'; expected {string.Join(", ", Kinds.Keys)}.");
            }

            if (entry.Tag is null && entry.Inputs is null && entry.Range is null && entry.Condition is null)
            {
                throw new InvalidDataException($"{file}: deviation '{entry.Id}' has no case predicate; a deviation must select specific cases.");
            }

            entries.Add(entry);
        }

        return new DeviationList(entries);
    }

    /// <summary>The entries that apply to a suite.</summary>
    /// <param name="suite">The suite name.</param>
    /// <returns>The entries.</returns>
    public IReadOnlyList<Deviation> For(string suite) => Entries.Where(e => e.Suite == suite).ToList();

    private static string Required(JsonElement item, string name, string file) =>
        Optional(item, name) is { Length: > 0 } value ? value : throw new InvalidDataException($"{file}: a deviation entry has no '{name}'.");

    private static string? Optional(JsonElement item, string name) => item.TryGetProperty(name, out var value) ? value.GetString() : null;

    private static (double Lo, double Hi) Bounds(JsonElement pair)
    {
        var values = pair.EnumerateArray().ToArray();
        return (values[0].ValueKind == JsonValueKind.Null ? double.NegativeInfinity : values[0].GetDouble(),
            values[1].ValueKind == JsonValueKind.Null ? double.PositiveInfinity : values[1].GetDouble());
    }
}

/// <summary>One entry of the deviation list.</summary>
/// <param name="Id">A unique, stable identifier.</param>
/// <param name="Suite">The suite it applies to.</param>
/// <param name="Tag">Case tag predicate, or <c>null</c>.</param>
/// <param name="Inputs">Explicit input vectors, or <c>null</c>.</param>
/// <param name="Range">Closed input ranges by input name, or <c>null</c>.</param>
/// <param name="Outputs">The outputs excluded for a matching case, or <c>null</c> for all.</param>
/// <param name="Condition">A named condition (see <see cref="DeviationList.Conditions"/>), or <c>null</c>.</param>
/// <param name="Kind">One of <see cref="DeviationList.Kinds"/>.</param>
/// <param name="Reason">The one-line justification.</param>
internal sealed record Deviation(
    string Id,
    string Suite,
    string? Tag,
    double[][]? Inputs,
    IReadOnlyDictionary<string, (double Lo, double Hi)>? Range,
    string[]? Outputs,
    string? Condition,
    string Kind,
    string Reason)
{
    /// <summary>Whether the entry excludes output <paramref name="output"/> of a case.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="golden">The case.</param>
    /// <param name="output">The output index.</param>
    /// <param name="facts">Facts about the evaluation used by conditions.</param>
    /// <returns><c>true</c> when excluded.</returns>
    public bool Excludes(GoldenSuite suite, GoldenCase golden, int output, CaseFacts facts)
    {
        if (Outputs is not null && !Outputs.Contains(suite.Outputs[output]))
        {
            return false;
        }

        if (Tag is not null && golden.Tag != Tag)
        {
            return false;
        }

        if (Inputs is not null && !Inputs.Any(v => v.SequenceEqual(golden.In)))
        {
            return false;
        }

        if (Range is not null)
        {
            foreach (var (input, (lo, hi)) in Range)
            {
                var index = IndexOf(suite.Inputs, input, suite.Name);
                if (!(golden.In[index] >= lo && golden.In[index] <= hi))
                {
                    return false;
                }
            }
        }

        var outputName = suite.Outputs[output];
        return Condition switch
        {
            null => true,
            "sameTermFiredTwice" => facts.SameTermFiredTwice(outputName),
            "noRuleFired" => facts.NoRuleFired(outputName),
            "singlePropositionPartial" => facts.SinglePropositionPartial(outputName),
            "skfuzzyBisectorAfterGap" => facts.SkfuzzyBisectorAfterGap(outputName),
            "bisectorNotUnique" => facts.BisectorNotUnique(outputName),
            "ruleWithoutOutputFired" => facts.RuleWithoutOutputFired(outputName),
            _ => throw new InvalidOperationException($"Unknown condition '{Condition}'."),
        };
    }

    /// <summary>Checks that every name the entry uses exists in its suite.</summary>
    /// <param name="suite">The suite.</param>
    public void Validate(GoldenSuite suite)
    {
        foreach (var name in Outputs ?? [])
        {
            IndexOf(suite.Outputs, name, suite.Name);
        }

        foreach (var name in Range?.Keys ?? [])
        {
            IndexOf(suite.Inputs, name, suite.Name);
        }

        if (Inputs?.Any(v => v.Length != suite.Inputs.Count) == true)
        {
            throw new InvalidDataException($"Deviation '{Id}': an input vector does not have {suite.Inputs.Count} values.");
        }
    }

    private static int IndexOf(IReadOnlyList<string> names, string name, string suite)
    {
        for (var i = 0; i < names.Count; i++)
        {
            if (names[i] == name)
            {
                return i;
            }
        }

        throw new InvalidDataException($"Suite '{suite}' has no variable named '{name}'.");
    }
}

/// <summary>
/// Facts about one evaluation of a model, for the deviation conditions; computed from
/// <see cref="FuzzySystem.Explain(ReadOnlySpan{double})"/> of the system the suite is replayed with.
/// </summary>
internal sealed class CaseFacts
{
    private readonly Explanation _explanation;

    private CaseFacts(Explanation explanation) => _explanation = explanation;

    /// <summary>Explains a case.</summary>
    /// <param name="system">The system.</param>
    /// <param name="inputs">The inputs in the system's declared order.</param>
    /// <returns>The facts.</returns>
    public static CaseFacts Of(FuzzySystem system, double[] inputs) => new(system.Explain(inputs));

    /// <summary>Facts from an existing explanation.</summary>
    /// <param name="explanation">The explanation.</param>
    /// <returns>The facts.</returns>
    public static CaseFacts Of(Explanation explanation) => new(explanation);

    /// <summary>Two or more rules with a positive activation conclude the same term of the output.</summary>
    /// <param name="output">The output name.</param>
    /// <returns>The fact.</returns>
    public bool SameTermFiredTwice(string output) =>
        Concluding(output).Where(r => r.Activation > 0)
            .SelectMany(r => r.Rule.Consequents.Where(c => c.VariableName == output).Select(c => c.TermName))
            .GroupBy(t => t, StringComparer.Ordinal).Any(g => g.Count() >= 2);

    /// <summary>No rule that concludes the output has a positive activation.</summary>
    /// <param name="output">The output name.</param>
    /// <returns>The fact.</returns>
    public bool NoRuleFired(string output) => !Concluding(output).Any(r => r.Activation > 0);

    /// <summary>A rule that does not conclude the output has a positive activation.</summary>
    /// <param name="output">The output name.</param>
    /// <returns>The fact.</returns>
    public bool RuleWithoutOutputFired(string output) =>
        _explanation.Rules.Any(r => r.Activation > 0 && !r.Rule.Consequents.Any(c => c.VariableName == output));

    /// <summary>A rule that concludes the output has a single-proposition antecedent with a degree strictly inside (0, 1).</summary>
    /// <param name="output">The output name.</param>
    /// <returns>The fact.</returns>
    public bool SinglePropositionPartial(string output) =>
        Concluding(output).Any(r => r.Rule.Antecedent is Proposition && r.AntecedentDegree > 0 && r.AntecedentDegree < 1);

    /// <summary>
    /// Replays scikit-fuzzy 0.5.0's bisector bookkeeping on the sampled polygon: the segment where the accumulated area
    /// first reaches half the total directly follows a skipped (zero-area) segment, whose table entry skfuzzy reads as
    /// the area before the segment (0) although the true area before it is positive.
    /// </summary>
    /// <param name="output">The output name.</param>
    /// <returns>The fact.</returns>
    public bool SkfuzzyBisectorAfterGap(string output)
    {
        if (AggregatedSet(output) is not { } set)
        {
            return false;
        }

        ReadOnlySpan<double> x = set.X, y = set.Y;
        var total = 0.0;
        for (var i = 1; i < x.Length; i++)
        {
            total += SkfuzzySegmentArea(x[i - 1], x[i], y[i - 1], y[i]);
        }

        var half = total / 2;
        var before = 0.0;
        var previousSkipped = false;
        for (var i = 1; i < x.Length && total > 0; i++)
        {
            var skipped = (y[i - 1] == 0 && y[i] == 0) || x[i - 1] == x[i];
            var area = SkfuzzySegmentArea(x[i - 1], x[i], y[i - 1], y[i]);
            if (!skipped && before + area >= half)
            {
                return previousSkipped && before > 0;
            }

            before += area;
            previousSkipped = skipped;
        }

        return false;
    }

    /// <summary>Half of the aggregated set's area lies left of a zero-membership interval of positive length.</summary>
    /// <param name="output">The output name.</param>
    /// <returns>The fact.</returns>
    public bool BisectorNotUnique(string output)
    {
        if (AggregatedSet(output) is not { } set)
        {
            return false;
        }

        ReadOnlySpan<double> x = set.X, y = set.Y;
        var total = set.Area();
        var before = 0.0;
        for (var i = 1; i < x.Length && total > 0; i++)
        {
            if (x[i] > x[i - 1] && y[i - 1] == 0 && y[i] == 0 && before > 0 && before < total
                && Math.Abs(before - (total / 2)) <= 1e-9 * total)
            {
                return true;
            }

            before += (x[i] - x[i - 1]) * (y[i - 1] + y[i]) / 2;
        }

        return false;
    }

    private static double SkfuzzySegmentArea(double x1, double x2, double y1, double y2) =>
        (y1 == 0 && y2 == 0) || x1 == x2 ? 0
        : y1 == y2 ? (x2 - x1) * y1
        : y1 == 0 ? 0.5 * (x2 - x1) * y2
        : y2 == 0 ? 0.5 * (x2 - x1) * y1
        : 0.5 * (x2 - x1) * (y1 + y2);

    private PiecewiseLinear? AggregatedSet(string output) =>
        _explanation.Outputs.Single(o => o.Variable.Name == output).AggregatedSet;

    private IEnumerable<RuleExplanation> Concluding(string output) =>
        _explanation.Rules.Where(r => r.Rule.Consequents.Any(c => c.VariableName == output));
}
