using System;
using System.Collections.Generic;
using System.Linq;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// The edit operations of the model editor, on a <see cref="ModelDocument"/>. They never validate: any state they
    /// produce is shown with the library's message for it. What they keep consistent is what the user cannot see from
    /// the field they changed: rules follow renamed variables and terms, and Sugeno <c>Linear</c> terms keep one
    /// coefficient per input when inputs are added, removed or reordered.
    /// </summary>
    internal static class ModelEdits
    {
        /// <summary>The largest resolution of a sampled integration (the library's <c>Integration.MaxResolution</c>).</summary>
        public const int MaxResolution = 1_000_000;

        /// <summary>The smallest resolution of a sampled integration.</summary>
        public const int MinResolution = 2;

        /// <summary>The text of a new model: one input, one output, two terms each and one rule, written by the library.</summary>
        public static string NewModelText(string name, string newLine = "\n")
        {
            var system = FuzzySystem.Mamdani()
                .Named(ModelValidator.SystemNameProblem(name) == null ? name ?? string.Empty : string.Empty)
                .Input("input", 0, 1, v => v.Triangle("low", 0, 0, 1).Triangle("high", 0, 1, 1))
                .Output("output", 0, 1, v => v.Triangle("low", 0, 0, 1).Triangle("high", 0, 1, 1))
                .Rule("if input is low then output is low")
                .Build();
            return system.ToFll(new IO.FllWriteOptions { NewLine = newLine });
        }

        // ------------------------------------------------------------------------------------------------------------
        // Settings
        // ------------------------------------------------------------------------------------------------------------

        public static void SetName(ModelDocument document, string name) => document.name = name ?? string.Empty;

        public static void SetConjunction(ModelDocument document, string norm) => document.conjunction = norm;

        public static void SetDisjunction(ModelDocument document, string norm) => document.disjunction = norm;

        public static void SetImplication(ModelDocument document, string norm) => document.implication = norm;

        /// <summary>Sets the aggregation of every output (the <c>.fll</c> format stores it per output).</summary>
        public static void SetAggregation(ModelDocument document, string norm)
        {
            foreach (var output in document.outputs)
            {
                output.aggregation = norm;
            }
        }

        /// <summary>Sets the integration of every output; the resolution is kept within the library's limits.</summary>
        public static void SetIntegration(ModelDocument document, IntegrationKind kind, int resolution)
        {
            resolution = Math.Min(Math.Max(resolution, MinResolution), MaxResolution);
            foreach (var output in document.outputs)
            {
                output.integration = kind;
                output.resolution = resolution;
            }
        }

        /// <summary>The aggregation all outputs share, or <c>null</c> when they differ or there are none.</summary>
        public static string CommonAggregation(ModelDocument document)
        {
            var values = document.outputs.Select(o => o.aggregation).Distinct(StringComparer.Ordinal).ToList();
            return values.Count == 1 ? values[0] : null;
        }

        /// <summary>The integration all integral outputs share, or <c>false</c> when they differ or there are none.</summary>
        public static bool TryGetCommonIntegration(ModelDocument document, out IntegrationKind kind, out int resolution)
        {
            var integral = document.outputs.Where(o => !o.IsWeighted).ToList();
            kind = integral.Count > 0 ? integral[0].integration : IntegrationKind.Auto;
            resolution = integral.Count > 0 ? integral[0].resolution : 100;
            var sampled = kind != IntegrationKind.Auto && kind != IntegrationKind.Exact;
            var firstKind = kind;
            var firstResolution = resolution;
            return integral.Count > 0 && integral.All(o => o.integration == firstKind && (!sampled || o.resolution == firstResolution));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Variables
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>Adds an input or output with a free name and the range [0, 1]; a new output takes the defuzzification of the first one.</summary>
        public static VariableDocument AddVariable(ModelDocument document, bool input)
        {
            var name = FreeName(input ? "input" : "output", document.AllVariables().SelectMany(v => new[] { v.name, v.ruleName }));
            var variable = new VariableDocument { id = document.NewId(), name = name, ruleName = name, min = 0, max = 1 };
            if (input)
            {
                variable.outOfRange = OutOfRangePolicy.Clamp;
                foreach (var term in LinearTerms(document))
                {
                    term.parameters = Insert(term.parameters, Math.Min(document.inputs.Count, term.parameters.Length), 0.0);
                }

                document.inputs.Add(variable);
            }
            else
            {
                var model = document.outputs.FirstOrDefault();
                variable.aggregation = model?.aggregation ?? "Maximum";
                variable.defuzzifier = model?.defuzzifier ?? "Centroid";
                variable.integration = model?.integration ?? IntegrationKind.Auto;
                variable.resolution = model?.resolution ?? 100;
                variable.defaultValue = 0.5; // the middle of the range, the library's default
                document.outputs.Add(variable);
            }

            return variable;
        }

        /// <summary>Removes a variable; rules that use it stay and report it as unknown.</summary>
        public static void RemoveVariable(ModelDocument document, int id)
        {
            var index = document.inputs.FindIndex(v => v.id == id);
            if (index >= 0)
            {
                foreach (var term in LinearTerms(document))
                {
                    if (index < term.parameters.Length)
                    {
                        term.parameters = term.parameters.Where((_, i) => i != index).ToArray();
                    }
                }

                document.inputs.RemoveAt(index);
                return;
            }

            document.outputs.RemoveAll(v => v.id == id);
        }

        /// <summary>Moves a variable within its list (inputs or outputs).</summary>
        public static void MoveVariable(ModelDocument document, int id, int newIndex)
        {
            var list = document.ListOf(id);
            if (list == null)
            {
                return;
            }

            var from = list.FindIndex(v => v.id == id);
            newIndex = Math.Min(Math.Max(newIndex, 0), list.Count - 1);
            if (from == newIndex)
            {
                return;
            }

            var variable = list[from];
            list.RemoveAt(from);
            list.Insert(newIndex, variable);
            if (list == document.inputs)
            {
                // Linear coefficients are positional: one per input in declared order.
                foreach (var term in LinearTerms(document))
                {
                    if (from < term.parameters.Length && newIndex < term.parameters.Length)
                    {
                        var p = term.parameters.ToList();
                        var coefficient = p[from];
                        p.RemoveAt(from);
                        p.Insert(newIndex, coefficient);
                        term.parameters = p.ToArray();
                    }
                }
            }
        }

        /// <summary>
        /// Renames a variable. The rules that use it are rewritten once the new name is a valid identifier that no other
        /// variable has or is referred to by; until then they keep the last such name.
        /// </summary>
        public static void RenameVariable(ModelDocument document, int id, string name)
        {
            var variable = document.FindVariable(id);
            if (variable == null)
            {
                return;
            }

            variable.name = (name ?? string.Empty).Trim();
            SettleRenames(document);
        }

        public static void SetRange(ModelDocument document, int id, double min, double max)
        {
            var variable = document.FindVariable(id);
            if (variable != null)
            {
                variable.min = min;
                variable.max = max;
            }
        }

        public static void SetOutOfRange(ModelDocument document, int id, OutOfRangePolicy policy)
        {
            var variable = document.FindVariable(id);
            if (variable != null)
            {
                variable.outOfRange = policy;
            }
        }

        public static void SetLockRange(ModelDocument document, int id, bool lockRange)
        {
            var variable = document.FindVariable(id);
            if (variable != null)
            {
                variable.lockRange = lockRange;
            }
        }

        public static void SetDefuzzifier(ModelDocument document, int id, string defuzzifier)
        {
            var variable = document.FindVariable(id);
            if (variable != null)
            {
                variable.defuzzifier = defuzzifier;
            }
        }

        public static void SetDefault(ModelDocument document, int id, double value)
        {
            var variable = document.FindVariable(id);
            if (variable != null)
            {
                variable.defaultValue = value;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Terms
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Adds a term in the widest gap between the peaks of the existing terms (and the ends of the range): a Triangle,
        /// or for a weighted output a Constant (Sugeno) or a Ramp (Tsukamoto), so the model keeps its kind.
        /// </summary>
        public static TermDocument AddTerm(ModelDocument document, int variableId)
        {
            var variable = document.FindVariable(variableId);
            if (variable == null)
            {
                return null;
            }

            var inputCount = document.inputs.Count;
            var (min, max) = UsableRange(variable);
            var positions = new List<double> { min, max };
            foreach (var term in variable.terms)
            {
                if (TermCatalog.TryGetFootprint(TermCatalog.TryCreate(term.type, term.parameters, inputCount), min, max, out _, out var peak, out _))
                {
                    positions.Add(Math.Min(Math.Max(peak, min), max));
                }
            }

            // The first of the widest gaps, from the left.
            positions = positions.Distinct().OrderBy(x => x).ToList();
            double left = min, right = max;
            var widest = 0.0;
            for (var i = 0; i + 1 < positions.Count; i++)
            {
                if (positions[i + 1] - positions[i] > widest)
                {
                    widest = positions[i + 1] - positions[i];
                    left = positions[i];
                    right = positions[i + 1];
                }
            }

            var middle = ModelNumber.Snap(0.5 * (left + right), ModelNumber.DecimalStepBelow((max - min) / 1000));
            string type;
            double[] parameters;
            var isOutput = !document.IsInput(variableId);
            if (isOutput && (variable.terms.Any(t => TermCatalog.IsSugeno(t.type)) || (variable.IsWeighted && variable.terms.Count == 0)))
            {
                type = "Constant";
                parameters = new[] { middle };
            }
            else if (isOutput && variable.IsWeighted)
            {
                type = "Ramp";
                parameters = new[] { left, right };
            }
            else
            {
                type = "Triangle";
                parameters = new[] { left, middle, right };
            }

            var name = FreeName("term", variable.terms.SelectMany(t => new[] { t.name, t.ruleName }), numberFrom: variable.terms.Count + 1);
            var added = new TermDocument { id = document.NewId(), name = name, ruleName = name, type = type, parameters = parameters };
            variable.terms.Add(added);
            return added;
        }

        /// <summary>Removes a term; rules that use it stay and report it as unknown.</summary>
        public static void RemoveTerm(ModelDocument document, int termId) => document.VariableOfTerm(termId)?.terms.RemoveAll(t => t.id == termId);

        /// <summary>Renames a term; rules follow as for <see cref="RenameVariable"/>.</summary>
        public static void RenameTerm(ModelDocument document, int termId, string name)
        {
            var term = document.VariableOfTerm(termId)?.FindTerm(termId);
            if (term == null)
            {
                return;
            }

            term.name = (name ?? string.Empty).Trim();
            SettleRenames(document);
        }

        /// <summary>
        /// Changes a term's type, with parameters that cover the same part of the range (its support and peak) and the
        /// same height.
        /// </summary>
        public static void SetTermType(ModelDocument document, int termId, string type)
        {
            var variable = document.VariableOfTerm(termId);
            var term = variable?.FindTerm(termId);
            if (term == null || term.type == type || TermCatalog.Find(type) == null)
            {
                return;
            }

            var inputCount = document.inputs.Count;
            var (min, max) = UsableRange(variable);
            var function = TermCatalog.TryCreate(term.type, term.parameters, inputCount);
            if (!TermCatalog.TryGetFootprint(function, min, max, out var left, out var peak, out var right))
            {
                left = min;
                peak = 0.5 * (min + max);
                right = max;
            }

            var step = ModelNumber.DecimalStepBelow((max - min) / 1000);
            var height = TermCatalog.Height(term, inputCount);
            term.type = type;
            term.parameters = TermCatalog.DefaultParameters(type, ModelNumber.Snap(left, step), ModelNumber.Snap(peak, step), ModelNumber.Snap(right, step), height, inputCount);
        }

        /// <summary>Sets one parameter as typed; the library reports a value that makes the term invalid.</summary>
        public static void SetParameter(ModelDocument document, int termId, int index, double value)
        {
            var term = document.VariableOfTerm(termId)?.FindTerm(termId);
            if (term == null || index < 0)
            {
                return;
            }

            var p = term.parameters.ToList();
            while (p.Count <= index)
            {
                p.Add(0);
            }

            p[index] = value;
            term.parameters = p.ToArray();
        }

        /// <summary>Sets the height (written only when it is not 1, as the library does).</summary>
        public static void SetHeight(ModelDocument document, int termId, double height)
        {
            var term = document.VariableOfTerm(termId)?.FindTerm(termId);
            if (term != null)
            {
                term.parameters = TermCatalog.WithHeight(term, height, document.inputs.Count);
            }
        }

        /// <summary>
        /// Moves a drag handle to <paramref name="x"/>: snapped to 1/100 of the range with <paramref name="snapToGrid"/>,
        /// otherwise to a short decimal finer than a pixel; kept in the range and by its neighbours valid.
        /// </summary>
        public static void DragHandle(ModelDocument document, int termId, int parameter, double x, bool snapToGrid)
        {
            var variable = document.VariableOfTerm(termId);
            var term = variable?.FindTerm(termId);
            if (term == null)
            {
                return;
            }

            var (min, max) = UsableRange(variable);
            term.parameters = TermCatalog.Drag(term, parameter, x, min, max, DragStep(min, max, snapToGrid));
        }

        /// <summary>The step a dragged value is rounded to: 1/100 of the range when snapping, else a decimal step of at most 1/1000.</summary>
        public static double DragStep(double min, double max, bool snapToGrid) =>
            snapToGrid ? (max - min) / 100 : ModelNumber.DecimalStepBelow((max - min) / 1000);

        /// <summary>Adds a point to a Discrete term, after the last one.</summary>
        public static void AddDiscretePoint(ModelDocument document, int termId)
        {
            var variable = document.VariableOfTerm(termId);
            var term = variable?.FindTerm(termId);
            if (term == null || term.type != "Discrete")
            {
                return;
            }

            var height = TermCatalog.Height(term, document.inputs.Count);
            var pairs = term.parameters.Length / 2;
            var points = term.parameters.Take(2 * pairs).ToList();
            var (_, max) = UsableRange(variable);
            var lastX = pairs > 0 ? points[(2 * pairs) - 2] : max;
            points.Add(Math.Max(lastX, max));
            points.Add(0);
            if (height != 1.0)
            {
                points.Add(height);
            }

            term.parameters = points.ToArray();
        }

        /// <summary>Removes point <paramref name="index"/> of a Discrete term (one point always stays).</summary>
        public static void RemoveDiscretePoint(ModelDocument document, int termId, int index)
        {
            var term = document.VariableOfTerm(termId)?.FindTerm(termId);
            var pairs = term == null ? 0 : term.parameters.Length / 2;
            if (term == null || term.type != "Discrete" || pairs <= 1 || index < 0 || index >= pairs)
            {
                return;
            }

            term.parameters = term.parameters.Where((_, i) => i != 2 * index && i != (2 * index) + 1).ToArray();
        }

        // ------------------------------------------------------------------------------------------------------------
        // Rules
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>Adds an empty rule at <paramref name="index"/> (or at the end).</summary>
        public static RuleDocument AddRule(ModelDocument document, int index = -1)
        {
            var rule = new RuleDocument { id = document.NewId() };
            if (index < 0 || index > document.rules.Count)
            {
                document.rules.Add(rule);
            }
            else
            {
                document.rules.Insert(index, rule);
            }

            return rule;
        }

        public static void RemoveRule(ModelDocument document, int id) => document.rules.RemoveAll(r => r.id == id);

        public static void MoveRule(ModelDocument document, int id, int newIndex)
        {
            var from = document.rules.FindIndex(r => r.id == id);
            if (from < 0)
            {
                return;
            }

            newIndex = Math.Min(Math.Max(newIndex, 0), document.rules.Count - 1);
            var rule = document.rules[from];
            document.rules.RemoveAt(from);
            document.rules.Insert(newIndex, rule);
        }

        /// <summary>Sets a rule's text as one line; a trailing <c>with &lt;weight&gt;</c> moves into the weight.</summary>
        public static void SetRuleText(ModelDocument document, int id, string text)
        {
            var rule = document.FindRule(id);
            if (rule == null)
            {
                return;
            }

            var line = RuleText.SingleLine(text);
            var bare = RuleText.SplitWeight(line, out var weight);
            rule.text = bare;
            if (weight.HasValue)
            {
                rule.weight = weight.Value;
            }
        }

        /// <summary>Sets a rule's weight, kept in [0, 1] (NaN is ignored).</summary>
        public static void SetRuleWeight(ModelDocument document, int id, double weight)
        {
            var rule = document.FindRule(id);
            if (rule != null && !double.IsNaN(weight))
            {
                rule.weight = Math.Min(Math.Max(weight, 0.0), 1.0);
                if (rule.weight == 0)
                {
                    rule.weight = 0.0; // never −0, which the rule language cannot read back
                }
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Rewrites the rules for every pending rename: a variable or term whose name differs from the name the rules use
        /// gets the rules rewritten once its name is a valid identifier that nothing else has or is referred to by.
        /// </summary>
        public static void SettleRenames(ModelDocument document)
        {
            bool changed;
            do
            {
                changed = false;
                foreach (var variable in document.AllVariables())
                {
                    if (variable.name != variable.ruleName && IsFree(variable.name, document.AllVariables().Where(v => v != variable).SelectMany(v => new[] { v.name, v.ruleName })))
                    {
                        if (variable.ruleName.Length > 0)
                        {
                            foreach (var rule in document.rules)
                            {
                                rule.text = RuleText.RenameVariable(rule.text, variable.ruleName, variable.name);
                            }
                        }

                        variable.ruleName = variable.name;
                        changed = true;
                    }

                    foreach (var term in variable.terms)
                    {
                        if (term.name != term.ruleName && IsFree(term.name, variable.terms.Where(t => t != term).SelectMany(t => new[] { t.name, t.ruleName })))
                        {
                            if (term.ruleName.Length > 0)
                            {
                                foreach (var rule in document.rules)
                                {
                                    rule.text = RuleText.RenameTerm(rule.text, variable.ruleName, term.ruleName, term.name);
                                }
                            }

                            term.ruleName = term.name;
                            changed = true;
                        }
                    }
                }
            }
            while (changed);
        }

        /// <summary>The range of a variable, or [0, 1] while it is invalid, for placing new and dragged terms.</summary>
        public static (double Min, double Max) UsableRange(VariableDocument variable) =>
            variable.min < variable.max && !double.IsInfinity(variable.min) && !double.IsInfinity(variable.max) && !double.IsInfinity(variable.max - variable.min)
                ? (variable.min, variable.max)
                : (0.0, 1.0);

        private static bool IsFree(string name, IEnumerable<string> others) =>
            ModelValidator.NameProblem(name) == null && !others.Contains(name, StringComparer.Ordinal);

        /// <summary>The stem itself, or with the first number that makes it unused (from <paramref name="numberFrom"/> when given).</summary>
        private static string FreeName(string stem, IEnumerable<string> taken, int numberFrom = 0)
        {
            var used = new HashSet<string>(taken, StringComparer.Ordinal);
            if (numberFrom <= 0 && !used.Contains(stem))
            {
                return stem;
            }

            for (var n = numberFrom > 0 ? numberFrom : 2; ; n++)
            {
                var candidate = stem + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!used.Contains(candidate))
                {
                    return candidate;
                }
            }
        }

        private static IEnumerable<TermDocument> LinearTerms(ModelDocument document) =>
            document.outputs.SelectMany(o => o.terms).Where(t => t.type == "Linear");

        private static double[] Insert(double[] values, int index, double value)
        {
            var list = values.ToList();
            list.Insert(Math.Min(Math.Max(index, 0), list.Count), value);
            return list.ToArray();
        }
    }
}
