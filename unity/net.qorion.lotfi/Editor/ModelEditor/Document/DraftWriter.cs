using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// Substitutes that let validation continue past a problem: a valid placeholder for a name, a range, a term or a rule
    /// that the library has already reported, so that the next read finds the next problem instead of the same one.
    /// </summary>
    internal sealed class DraftPlan
    {
        public bool OmitName { get; set; }

        public Dictionary<int, string> VariableNames { get; } = new Dictionary<int, string>();

        public Dictionary<int, string> TermNames { get; } = new Dictionary<int, string>();

        public Dictionary<int, string> Terms { get; } = new Dictionary<int, string>();

        public HashSet<int> Ranges { get; } = new HashSet<int>();

        public Dictionary<int, string> Rules { get; } = new Dictionary<int, string>();

        public DraftPlan Clone()
        {
            var copy = new DraftPlan { OmitName = OmitName };
            foreach (var pair in VariableNames)
            {
                copy.VariableNames.Add(pair.Key, pair.Value);
            }

            foreach (var pair in TermNames)
            {
                copy.TermNames.Add(pair.Key, pair.Value);
            }

            foreach (var pair in Terms)
            {
                copy.Terms.Add(pair.Key, pair.Value);
            }

            copy.Ranges.UnionWith(Ranges);
            foreach (var pair in Rules)
            {
                copy.Rules.Add(pair.Key, pair.Value);
            }

            return copy;
        }

        public string NameOf(VariableDocument variable) =>
            VariableNames.TryGetValue(variable.id, out var name) ? name : variable.name;

        public string NameOf(TermDocument term) =>
            TermNames.TryGetValue(term.id, out var name) ? name : term.name;
    }

    /// <summary>
    /// Writes a document as <c>.fll</c> text in the layout of the library's writer and remembers which item and field
    /// each line came from, so that the line of an error the library reports leads back to the field that caused it.
    /// </summary>
    internal sealed class DraftWriter
    {
        /// <summary>The resolution the library's writer puts in the defuzzifier line of an Auto or Exact output.</summary>
        private const int DirectiveResolution = 1000;

        private readonly StringBuilder _text = new StringBuilder();
        private readonly List<Target> _targets = new List<Target>();
        private readonly string _newLine;

        private DraftWriter(string newLine) => _newLine = newLine;

        /// <summary>The <c>.fll</c> text.</summary>
        public string Text => _text.ToString();

        /// <summary>The item and field of a 1-based line.</summary>
        public Target TargetOf(int line) => line >= 1 && line <= _targets.Count ? _targets[line - 1] : Target.Model;

        /// <summary>Writes the document with the plan's substitutes.</summary>
        public static DraftWriter Write(ModelDocument document, DraftPlan plan, string newLine = "\n")
        {
            var writer = new DraftWriter(newLine);
            var name = plan.OmitName ? string.Empty : document.name;
            writer.Line(Target.Setting(Field.Name), name.Length == 0 ? "Engine:" : "Engine: " + name);
            foreach (var input in document.inputs)
            {
                writer.Line(Target.Variable(input.id, Field.Name), "InputVariable: " + plan.NameOf(input));
                writer.Line(Target.Variable(input.id), "  enabled: true");
                writer.Range(input, plan);
                writer.Line(Target.Variable(input.id, Field.OutOfRange), "  lock-range: " + Boolean(input.outOfRange == OutOfRangePolicy.Clamp));
                if (input.outOfRange == OutOfRangePolicy.Throw)
                {
                    writer.Line(Target.Variable(input.id, Field.OutOfRange), "  # lotfi: out-of-range Throw");
                }

                writer.Terms(input, plan, document.inputs.Count);
            }

            foreach (var output in document.outputs)
            {
                writer.Line(Target.Variable(output.id, Field.Name), "OutputVariable: " + plan.NameOf(output));
                writer.Line(Target.Variable(output.id), "  enabled: true");
                writer.Range(output, plan);
                writer.Line(Target.Variable(output.id, Field.LockRange), "  lock-range: " + Boolean(output.lockRange));
                writer.Line(Target.Setting(Field.Aggregation), "  aggregation: " + output.aggregation);
                if (output.IsWeighted)
                {
                    writer.Line(Target.Variable(output.id, Field.Defuzzifier), "  defuzzifier: " + output.defuzzifier);
                }
                else
                {
                    // As the library's writer: integrations other than Midpoint are kept as a directive, and the
                    // defuzzifier line carries the sampling resolution (a placeholder for Auto and Exact).
                    var sampled = output.integration == IntegrationKind.Midpoint || output.integration == IntegrationKind.Riemann || output.integration == IntegrationKind.Trapezoid;
                    if (output.integration != IntegrationKind.Midpoint)
                    {
                        var value = sampled ? $"{output.integration} {ModelNumber.Format(output.resolution)}" : output.integration.ToString();
                        writer.Line(Target.Setting(Field.Integration), "  # lotfi: integration " + value);
                    }

                    var resolution = sampled ? output.resolution : DirectiveResolution;
                    writer.Line(Target.Variable(output.id, Field.Defuzzifier), $"  defuzzifier: {output.defuzzifier} {ModelNumber.Format(resolution)}");
                }

                writer.Line(Target.Variable(output.id, Field.Default), "  default: " + ModelNumber.Format(output.defaultValue));
                writer.Line(Target.Variable(output.id), "  lock-previous: false");
                writer.Terms(output, plan, document.inputs.Count);
            }

            writer.Line(new Target(TargetKind.Rules), "RuleBlock: " + KindName(document));
            writer.Line(new Target(TargetKind.Rules), "  enabled: true");
            writer.Line(Target.Setting(Field.Conjunction), "  conjunction: " + document.conjunction);
            writer.Line(Target.Setting(Field.Disjunction), "  disjunction: " + document.disjunction);
            writer.Line(Target.Setting(Field.Implication), "  implication: " + document.implication);
            writer.Line(new Target(TargetKind.Rules), "  activation: General");
            foreach (var rule in document.rules)
            {
                var text = plan.Rules.TryGetValue(rule.id, out var placeholder) ? placeholder : RuleLine(rule);
                writer.Line(Target.Rule(rule.id), ("  rule: " + text).TrimEnd());
            }

            return writer;
        }

        /// <summary>A rule as the <c>.fll</c> line value: the text and, unless it is 1, the weight.</summary>
        public static string RuleLine(RuleDocument rule)
        {
            var text = RuleText.SingleLine(rule.text);
            return rule.weight == 1.0 ? text : $"{text} with {ModelNumber.Format(rule.weight)}";
        }

        /// <summary>
        /// The rule block name the library's writer uses: the system kind, as its reader infers it from the first output
        /// whose defuzzifier and terms decide it (an integral defuzzifier means Mamdani).
        /// </summary>
        public static string KindName(ModelDocument document)
        {
            foreach (var output in document.outputs)
            {
                if (!output.IsWeighted)
                {
                    return "mamdani";
                }

                if (output.terms.Count > 0)
                {
                    return output.terms.Any(t => TermCatalog.IsSugeno(t.type)) ? "sugeno" : "tsukamoto";
                }
            }

            return "sugeno";
        }

        private static string Boolean(bool value) => value ? "true" : "false";

        private void Range(VariableDocument variable, DraftPlan plan)
        {
            var (min, max) = plan.Ranges.Contains(variable.id) ? (0.0, 1.0) : (variable.min, variable.max);
            Line(Target.Variable(variable.id, Field.Range), $"  range: {ModelNumber.Format(min)} {ModelNumber.Format(max)}");
        }

        private void Terms(VariableDocument variable, DraftPlan plan, int inputCount)
        {
            foreach (var term in variable.terms)
            {
                string body;
                if (!plan.Terms.TryGetValue(term.id, out body))
                {
                    var line = new StringBuilder(term.type);
                    foreach (var parameter in term.parameters)
                    {
                        line.Append(' ').Append(ModelNumber.Format(parameter));
                    }

                    body = line.ToString();
                }

                // A term that the library could build on its own but rejects here is of the wrong type for its place.
                var field = TermCatalog.TryCreate(term.type, term.parameters, inputCount) == null ? Field.Parameters : Field.Type;
                Line(Target.Term(variable.id, term.id, field), $"  term: {plan.NameOf(term)} {body}");
            }
        }

        private void Line(Target target, string text)
        {
            _text.Append(text).Append(_newLine);
            _targets.Add(target);
        }
    }
}
