using System.Linq;
using System.Text;

namespace Lotfi.IO;

/// <summary>Writes a <see cref="FuzzySystem"/> in the FuzzyLite Language (FuzzyLite 6 layout).</summary>
internal static class FllWriter
{
    /// <summary>The resolution written for integrations that FuzzyLite does not have (Auto, Exact): pyfuzzylite's default.</summary>
    private const int FallbackResolution = 1000;

    private const string Format = ".fll";

    /// <summary>A FuzzyLite hedge that Lotfi does not reserve, so it may name a Lotfi term.</summary>
    private const string AnyHedge = "any";

    public static string Write(FuzzySystem system, FllWriteOptions options)
    {
        var writer = new Writer(options);
        writer.Line(0, system.Name.Length == 0 ? "Engine:" : $"Engine: {SystemName(system.Name)}");
        foreach (var input in system.Inputs)
        {
            writer.Line(0, $"InputVariable: {input.Name}");
            writer.Line(1, "enabled: true");
            writer.Line(1, $"range: {ModelText.Number(input.Min)} {ModelText.Number(input.Max)}");
            writer.Line(1, $"lock-range: {Boolean(input.OutOfRange == OutOfRangePolicy.Clamp)}");
            if (input.OutOfRange == OutOfRangePolicy.Throw)
            {
                writer.Line(1, "# " + Directives.Text(Directives.OutOfRange, nameof(OutOfRangePolicy.Throw)));
            }

            WriteTerms(writer, input);
        }

        foreach (var output in system.Outputs)
        {
            BuiltIns.RequireBuiltIn(output.Aggregation, $"aggregation of output '{output.Name}'", Format);
            writer.Line(0, $"OutputVariable: {output.Name}");
            writer.Line(1, "enabled: true");
            writer.Line(1, $"range: {ModelText.Number(output.Min)} {ModelText.Number(output.Max)}");
            writer.Line(1, $"lock-range: {Boolean(output.ClampToRange)}");
            writer.Line(1, $"aggregation: {output.Aggregation.Name}");
            var defuzzifier = output.Defuzzifier;
            if (defuzzifier.Integration is { } integration)
            {
                if (integration.Kind != IntegrationKind.Midpoint)
                {
                    writer.Line(1, "# " + Directives.Text(Directives.Integration, Directives.FormatIntegration(integration)));
                }

                var resolution = integration.Kind is IntegrationKind.Auto or IntegrationKind.Exact ? FallbackResolution : integration.Resolution;
                writer.Line(1, $"defuzzifier: {defuzzifier.Name} {ModelText.Integer(resolution)}");
            }
            else
            {
                writer.Line(1, $"defuzzifier: {defuzzifier.Name}");
            }

            writer.Line(1, $"default: {ModelText.Number(output.DefaultValue)}");
            writer.Line(1, "lock-previous: false");
            WriteTerms(writer, output);
        }

        BuiltIns.RequireBuiltIn(system.Conjunction, "conjunction", Format);
        BuiltIns.RequireBuiltIn(system.Disjunction, "disjunction", Format);
        BuiltIns.RequireBuiltIn(system.Implication, "implication", Format);
        writer.Line(0, $"RuleBlock: {system.Kind.ToString().ToLowerInvariant()}");
        writer.Line(1, "enabled: true");
        writer.Line(1, $"conjunction: {system.Conjunction.Name}");
        writer.Line(1, $"disjunction: {system.Disjunction.Name}");
        writer.Line(1, $"implication: {system.Implication.Name}");
        writer.Line(1, "activation: General");
        for (var r = 0; r < system.Rules.Count; r++)
        {
            var rule = system.Rules[r];
            foreach (var hedge in rule.Antecedent.Propositions().SelectMany(p => p.Hedges).Where(h => !BuiltIns.IsBuiltIn(h)))
            {
                throw ModelText.Error($"Rule {ModelText.Integer(r + 1)} ('{rule.Text}') uses the custom hedge '{hedge.Name}', which cannot be written to {Format}; FuzzyLite knows not, very, somewhat, extremely and seldom.");
            }

            if (rule.Antecedent.Propositions().Any(p => p.TermName == AnyHedge))
            {
                throw ModelText.Error($"Rule {ModelText.Integer(r + 1)} ('{rule.Text}') uses a term named '{AnyHedge}', which FuzzyLite reads as its hedge 'any'; rename the term to write it to {Format}.");
            }

            writer.Line(1, $"rule: {rule.Text}");
        }

        return writer.ToString();
    }

    private static void WriteTerms(Writer writer, Variable variable)
    {
        foreach (var term in variable.Terms)
        {
            var function = term.Function;
            if (!FllTerms.IsWritable(function))
            {
                throw ModelText.Error($"Term '{term.Name}' of variable '{variable.Name}' is a {function.TypeName} membership function defined by code, which cannot be written to {Format}.");
            }

            var text = new StringBuilder("term: ").Append(term.Name).Append(' ').Append(function.TypeName);
            foreach (var parameter in function.Parameters)
            {
                text.Append(' ').Append(ModelText.Number(parameter));
            }

            writer.Line(1, text.ToString());
        }
    }

    private static string Boolean(bool value) => value ? "true" : "false";

    /// <summary>
    /// The system name, unless the reader could not read it back identically: it cuts the line at <c>#</c> (a comment),
    /// splits it at a line break and trims surrounding whitespace. Variable and term names are identifiers (letters,
    /// digits and <c>_</c>) by construction, so they are always safe.
    /// </summary>
    private static string SystemName(string name)
    {
        var problem = name.IndexOfAny(['\r', '\n']) >= 0 ? "a line break"
            : name.Contains('#') ? "'#', which starts a comment"
            : name.Trim().Length != name.Length ? "leading or trailing whitespace, which is trimmed when it is read"
            : null;
        return problem is null
            ? name
            : throw ModelText.Error($"The system name '{name}' contains {problem}, so it cannot be written to {Format} and read back unchanged; rename the system with Named().");
    }

    private sealed class Writer(FllWriteOptions options)
    {
        private readonly StringBuilder _text = new();

        public void Line(int depth, string text)
        {
            if (depth > 0)
            {
                _text.Append(options.Indent);
            }

            _text.Append(text).Append(options.NewLine);
        }

        public override string ToString() => _text.ToString();
    }
}
