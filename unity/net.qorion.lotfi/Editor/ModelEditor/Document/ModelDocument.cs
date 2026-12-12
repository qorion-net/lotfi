using System;
using System.Collections.Generic;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// The editable form of a <c>.fll</c> model: what the file says, field by field. It is plain serializable data, so
    /// Unity's Undo can record it, and it holds nothing the file does not hold except ids. Every item has an id that
    /// stays the same across edits, undo and saving, so that selection and problems can refer to it.
    /// </summary>
    /// <remarks>
    /// Field names follow Unity's serialization (public camelCase fields). The document is never compiled directly: the
    /// validator writes it as <c>.fll</c> text and reads that with the library, so the library decides what is valid.
    /// </remarks>
    [Serializable]
    internal sealed class ModelDocument
    {
        /// <summary>The engine name (<c>Engine:</c>).</summary>
        public string name = string.Empty;

        /// <summary>The input variables, in declared order.</summary>
        public List<VariableDocument> inputs = new List<VariableDocument>();

        /// <summary>The output variables, in declared order.</summary>
        public List<VariableDocument> outputs = new List<VariableDocument>();

        /// <summary>The rules, in order.</summary>
        public List<RuleDocument> rules = new List<RuleDocument>();

        /// <summary>The T-norm for <c>and</c>.</summary>
        public string conjunction = "Minimum";

        /// <summary>The S-norm for <c>or</c>.</summary>
        public string disjunction = "Maximum";

        /// <summary>The implication T-norm.</summary>
        public string implication = "Minimum";

        /// <summary>The next id to hand out; ids are unique among all items of the document.</summary>
        public int nextId = 1;

        /// <summary>A new id.</summary>
        public int NewId() => nextId++;

        /// <summary>The input or output with this id, or <c>null</c>.</summary>
        public VariableDocument FindVariable(int id)
        {
            foreach (var variable in inputs)
            {
                if (variable.id == id)
                {
                    return variable;
                }
            }

            foreach (var variable in outputs)
            {
                if (variable.id == id)
                {
                    return variable;
                }
            }

            return null;
        }

        /// <summary>Whether the variable with this id is an input.</summary>
        public bool IsInput(int id) => inputs.Exists(v => v.id == id);

        /// <summary>The list (inputs or outputs) that holds the variable with this id, or <c>null</c>.</summary>
        public List<VariableDocument> ListOf(int id) =>
            inputs.Exists(v => v.id == id) ? inputs : outputs.Exists(v => v.id == id) ? outputs : null;

        /// <summary>The variable that holds the term with this id, or <c>null</c>.</summary>
        public VariableDocument VariableOfTerm(int termId)
        {
            foreach (var variable in AllVariables())
            {
                if (variable.FindTerm(termId) != null)
                {
                    return variable;
                }
            }

            return null;
        }

        /// <summary>The rule with this id, or <c>null</c>.</summary>
        public RuleDocument FindRule(int id) => rules.Find(r => r.id == id);

        /// <summary>The inputs followed by the outputs.</summary>
        public IEnumerable<VariableDocument> AllVariables()
        {
            foreach (var variable in inputs)
            {
                yield return variable;
            }

            foreach (var variable in outputs)
            {
                yield return variable;
            }
        }

        /// <summary>
        /// A text that changes exactly when the model's content changes (names, numbers, rules, settings), but not
        /// when only ids change; two documents with the same key describe the same file.
        /// </summary>
        public string ContentKey()
        {
            var key = new System.Text.StringBuilder();
            key.Append(name).Append('\u001f').Append(conjunction).Append('\u001f').Append(disjunction).Append('\u001f').Append(implication).Append('\u001e');
            foreach (var variable in inputs)
            {
                variable.AppendKey(key, isInput: true);
            }

            key.Append('\u001d');
            foreach (var variable in outputs)
            {
                variable.AppendKey(key, isInput: false);
            }

            key.Append('\u001d');
            foreach (var rule in rules)
            {
                key.Append(rule.text).Append('\u001f').Append(ModelNumber.Format(rule.weight)).Append('\u001e');
            }

            return key.ToString();
        }
    }

    /// <summary>An input or output variable.</summary>
    [Serializable]
    internal sealed class VariableDocument
    {
        /// <summary>The id.</summary>
        public int id;

        /// <summary>The name as typed (possibly invalid while being edited).</summary>
        public string name = string.Empty;

        /// <summary>
        /// The last name that was a valid, unique identifier: the name the rules refer to. Renaming rewrites the rules
        /// from this name, so typing through an invalid or duplicate name on the way never breaks them.
        /// </summary>
        public string ruleName = string.Empty;

        /// <summary>The lower end of the range.</summary>
        public double min;

        /// <summary>The upper end of the range.</summary>
        public double max = 1.0;

        /// <summary>Inputs: what happens to values outside the range (<c>lock-range</c> and the Lotfi directive).</summary>
        public OutOfRangePolicy outOfRange = OutOfRangePolicy.Clamp;

        /// <summary>Outputs: whether the crisp value is clamped to the range (<c>lock-range</c>).</summary>
        public bool lockRange;

        /// <summary>Outputs: the aggregation S-norm.</summary>
        public string aggregation = "Maximum";

        /// <summary>Outputs: the FuzzyLite defuzzifier name.</summary>
        public string defuzzifier = "Centroid";

        /// <summary>Outputs with an integral defuzzifier: how the aggregated set is integrated.</summary>
        public IntegrationKind integration = IntegrationKind.Auto;

        /// <summary>Outputs: the resolution of a sampled integration (Midpoint, Riemann, Trapezoid).</summary>
        public int resolution = 100;

        /// <summary>Outputs: the value when no rule fires (NaN allowed).</summary>
        public double defaultValue = double.NaN;

        /// <summary>The terms, in order.</summary>
        public List<TermDocument> terms = new List<TermDocument>();

        /// <summary>The term with this id, or <c>null</c>.</summary>
        public TermDocument FindTerm(int termId) => terms.Find(t => t.id == termId);

        /// <summary>Whether the defuzzifier is WeightedAverage or WeightedSum (Sugeno and Tsukamoto outputs).</summary>
        public bool IsWeighted => TermCatalog.IsWeightedDefuzzifier(defuzzifier);

        /// <summary>Appends the content of the variable to a <see cref="ModelDocument.ContentKey"/>.</summary>
        public void AppendKey(System.Text.StringBuilder key, bool isInput)
        {
            key.Append(name).Append('\u001f').Append(ModelNumber.Format(min)).Append(' ').Append(ModelNumber.Format(max)).Append('\u001f');
            if (isInput)
            {
                key.Append((int)outOfRange);
            }
            else
            {
                key.Append(lockRange ? '1' : '0').Append(aggregation).Append('\u001f').Append(defuzzifier).Append('\u001f')
                    .Append((int)integration).Append(' ').Append(resolution).Append('\u001f').Append(ModelNumber.Format(defaultValue));
            }

            foreach (var term in terms)
            {
                key.Append('\u001f').Append(term.name).Append(' ').Append(term.type);
                foreach (var parameter in term.parameters)
                {
                    key.Append(' ').Append(ModelNumber.Format(parameter));
                }
            }

            key.Append('\u001e');
        }
    }

    /// <summary>A term: a name, a FuzzyLite type and its parameters.</summary>
    [Serializable]
    internal sealed class TermDocument
    {
        /// <summary>The id.</summary>
        public int id;

        /// <summary>The name as typed.</summary>
        public string name = string.Empty;

        /// <summary>The last valid, unique name: the name the rules refer to (see <see cref="VariableDocument.ruleName"/>).</summary>
        public string ruleName = string.Empty;

        /// <summary>The FuzzyLite type name, e.g. <c>Triangle</c>.</summary>
        public string type = "Triangle";

        /// <summary>
        /// The parameters as the library lists them (<see cref="MembershipFunction.Parameters"/>): FuzzyLite order,
        /// followed by the height only when it is not 1.
        /// </summary>
        public double[] parameters = Array.Empty<double>();
    }

    /// <summary>A rule: its text without the weight, and the weight.</summary>
    [Serializable]
    internal sealed class RuleDocument
    {
        /// <summary>The id.</summary>
        public int id;

        /// <summary>The rule in the rule language, without a trailing <c>with</c> weight.</summary>
        public string text = string.Empty;

        /// <summary>The weight in [0, 1].</summary>
        public double weight = 1.0;
    }
}
