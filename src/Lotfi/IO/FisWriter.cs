using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Lotfi.IO;

/// <summary>Writes a Mamdani or Sugeno <see cref="FuzzySystem"/> in the MATLAB Fuzzy Logic Toolbox text format.</summary>
internal static class FisWriter
{
    private const string Format = ".fis";

    public static string Write(FuzzySystem system, FisWriteOptions options)
    {
        if (system.Kind == SystemKind.Tsukamoto)
        {
            throw ModelText.Error("Tsukamoto systems cannot be written to .fis, which has Mamdani and Sugeno systems only; use .fll.");
        }

        var mamdani = system.Kind == SystemKind.Mamdani;
        var first = system.Outputs[0];
        foreach (var output in system.Outputs)
        {
            if (!ReferenceEquals(output.Aggregation, first.Aggregation) || output.Defuzzifier.Kind != first.Defuzzifier.Kind)
            {
                throw ModelText.Error($"Outputs '{first.Name}' and '{output.Name}' use different aggregations or defuzzifiers ({first.Aggregation}/{first.Defuzzifier.Name} and {output.Aggregation}/{output.Defuzzifier.Name}); a .fis file has one AggMethod and one DefuzzMethod for all outputs.");
            }
        }

        BuiltIns.RequireBuiltIn(system.Conjunction, "conjunction", Format);
        BuiltIns.RequireBuiltIn(system.Disjunction, "disjunction", Format);
        BuiltIns.RequireBuiltIn(system.Implication, "implication", Format);
        BuiltIns.RequireBuiltIn(first.Aggregation, "aggregation", Format);

        var text = new Writer(options.NewLine);
        text.Line("[System]");
        text.Line($"Name='{Quote(system.Name, "system name")}'");
        text.Line($"Type='{(mamdani ? "mamdani" : "sugeno")}'");
        text.Line("Version=2.0");
        text.Line($"NumInputs={ModelText.Integer(system.Inputs.Count)}");
        text.Line($"NumOutputs={ModelText.Integer(system.Outputs.Count)}");
        text.Line($"NumRules={ModelText.Integer(system.Rules.Count)}");
        text.Line($"AndMethod='{FisReader.MatlabName(system.Conjunction)}'");
        text.Line($"OrMethod='{FisReader.MatlabName(system.Disjunction)}'");
        text.Line($"ImpMethod='{FisReader.MatlabName(system.Implication)}'");
        text.Line($"AggMethod='{FisReader.MatlabName(first.Aggregation)}'");
        text.Line($"DefuzzMethod='{FisReader.MatlabName(first.Defuzzifier.Kind)}'");

        for (var i = 0; i < system.Inputs.Count; i++)
        {
            var input = system.Inputs[i];
            var directives = new List<string>();
            if (input.OutOfRange != FisReader.MatlabOutOfRange)
            {
                directives.Add(Directives.Text(Directives.OutOfRange, input.OutOfRange.ToString()));
            }

            WriteVariable(text, $"Input{ModelText.Integer(i + 1)}", input, directives);
        }

        for (var o = 0; o < system.Outputs.Count; o++)
        {
            var output = system.Outputs[o];
            var directives = new List<string>();
            if (output.Defuzzifier.Integration is { } integration && !integration.Equals(Integration.Riemann(FisReader.MatlabSamples)))
            {
                directives.Add(Directives.Text(Directives.Integration, Directives.FormatIntegration(integration)));
            }

            if (!output.DefaultValue.Equals(0.5 * (output.Min + output.Max)))
            {
                directives.Add(Directives.Text(Directives.Default, ModelText.Number(output.DefaultValue)));
            }

            if (output.ClampToRange)
            {
                directives.Add(Directives.Text(Directives.ClampToRange, "true"));
            }

            WriteVariable(text, $"Output{ModelText.Integer(o + 1)}", output, directives);
        }

        text.Line(string.Empty);
        text.Line("[Rules]");
        for (var r = 0; r < system.Rules.Count; r++)
        {
            text.Line(RuleLine(system, r));
        }

        return text.ToString();
    }

    private static void WriteVariable(Writer text, string section, Variable variable, List<string> directives)
    {
        text.Line(string.Empty);
        text.Line($"[{section}]");
        text.Line($"Name='{Quote(FisNames.ForWriting(variable.Name, variable.DisplayName), "name")}'");
        text.Line($"Range=[{ModelText.Number(variable.Min)} {ModelText.Number(variable.Max)}]");
        foreach (var directive in directives)
        {
            text.Line("% " + directive);
        }

        text.Line($"NumMFs={ModelText.Integer(variable.Terms.Count)}");
        for (var t = 0; t < variable.Terms.Count; t++)
        {
            var term = variable.Terms[t];
            var (type, parameters) = FisTerms.ToMatlab(term.Function, $"Term '{term.Name}' of variable '{variable.Name}'");
            var name = Quote(FisNames.ForWriting(term.Name, term.DisplayName), "name");
            text.Line($"MF{ModelText.Integer(t + 1)}='{name}':'{type}',[{string.Join(" ", parameters.Select(ModelText.Number))}]");
        }
    }

    /// <summary>
    /// <c>antecedent indices, consequent indices (weight) : connective</c>. The antecedent must be one proposition or a
    /// chain joined by a single connective, with at most one proposition per input and no hedge other than <c>not</c>.
    /// </summary>
    private static string RuleLine(FuzzySystem system, int index)
    {
        var rule = system.Rules[index];

        // Rendered only for an error: rules can be long.
        string Label() => $"Rule {ModelText.Integer(index + 1)} ('{rule.Text}')";
        var propositions = new List<Proposition>();
        bool? isAnd = null;
        Collect(rule.Antecedent, propositions, ref isAnd, Label);

        var antecedent = new int[system.Inputs.Count];
        foreach (var proposition in propositions)
        {
            var input = system.Inputs.IndexOf(proposition.VariableName);
            if (antecedent[input] != 0)
            {
                throw ModelText.Error($"{Label()} cannot be written to .fis: it uses input '{proposition.VariableName}' twice, but a .fis rule holds one term per input.");
            }

            var hedges = proposition.Hedges;
            if (hedges.Count > 1 || (hedges.Count == 1 && !ReferenceEquals(hedges[0], Hedge.Not)))
            {
                throw ModelText.Error($"{Label()} cannot be written to .fis: the hedge(s) '{string.Join(" ", hedges)}' have no .fis form; only 'not' (a negative index) is supported.");
            }

            var term = system.Inputs[input].Terms.IndexOf(proposition.TermName) + 1;
            antecedent[input] = hedges.Count == 1 ? -term : term;
        }

        var consequent = new int[system.Outputs.Count];
        foreach (var then in rule.Consequents)
        {
            var output = system.Outputs.IndexOf(then.VariableName);
            if (consequent[output] != 0)
            {
                throw ModelText.Error($"{Label()} cannot be written to .fis: it concludes output '{then.VariableName}' twice, but a .fis rule holds one term per output.");
            }

            consequent[output] = system.Outputs[output].Terms.IndexOf(then.TermName) + 1;
        }

        return $"{string.Join(" ", antecedent.Select(ModelText.Integer))}, {string.Join(" ", consequent.Select(ModelText.Integer))} ({ModelText.Number(rule.Weight)}) : {(isAnd ?? true ? "1" : "2")}";
    }

    /// <summary>Collects the propositions left to right with an explicit stack (rules can be long chains).</summary>
    private static void Collect(Expression antecedent, List<Proposition> propositions, ref bool? isAnd, System.Func<string> label)
    {
        var pending = new Stack<Expression>();
        pending.Push(antecedent);
        while (pending.Count > 0)
        {
            switch (pending.Pop())
            {
                case Proposition proposition:
                    propositions.Add(proposition);
                    break;
                case AndExpression and:
                    Connective(ref isAnd, true, label);
                    pending.Push(and.Right);
                    pending.Push(and.Left);
                    break;
                case OrExpression or:
                    Connective(ref isAnd, false, label);
                    pending.Push(or.Right);
                    pending.Push(or.Left);
                    break;
            }
        }
    }

    private static void Connective(ref bool? isAnd, bool value, System.Func<string> label)
    {
        if (isAnd is { } existing && existing != value)
        {
            throw ModelText.Error($"{label()} cannot be written to .fis: it mixes 'and' and 'or', but a .fis rule joins all its propositions with one connective.");
        }

        isAnd = value;
    }

    /// <summary>Escapes a MATLAB single-quoted string (<c>'</c> becomes <c>''</c>).</summary>
    private static string Quote(string text, string what) =>
        text.IndexOfAny(['\r', '\n']) < 0
            ? text.Replace("'", "''", System.StringComparison.Ordinal)
            : throw ModelText.Error($"The {what} '{text}' contains a line break, which cannot be written to {Format}.");

    private sealed class Writer(string newLine)
    {
        private readonly StringBuilder _text = new();

        public void Line(string line) => _text.Append(line).Append(newLine);

        public override string ToString() => _text.ToString();
    }
}
