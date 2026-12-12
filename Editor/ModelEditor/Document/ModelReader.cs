using System.Linq;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// Loads a document from model text through the library: the text is read by <see cref="FuzzySystem.FromFll"/> (or
    /// <see cref="FuzzySystem.FromFis"/>) and the document takes every value from the resulting system, exactly as the
    /// library's <c>.fll</c> writer would write it.
    /// </summary>
    internal static class ModelReader
    {
        /// <summary>Reads <c>.fll</c> text.</summary>
        /// <exception cref="FuzzyFormatException">The text does not parse.</exception>
        public static ModelDocument FromFll(string text) => FromSystem(FuzzySystem.FromFll(text));

        /// <summary>Reads MATLAB <c>.fis</c> text.</summary>
        /// <exception cref="FuzzyFormatException">The text does not parse.</exception>
        public static ModelDocument FromFis(string text) => FromSystem(FuzzySystem.FromFis(text));

        /// <summary>The document of a system.</summary>
        public static ModelDocument FromSystem(FuzzySystem system)
        {
            var document = new ModelDocument
            {
                name = system.Name,
                conjunction = system.Conjunction.Name,
                disjunction = system.Disjunction.Name,
                implication = system.Implication.Name,
            };

            foreach (var input in system.Inputs)
            {
                var variable = NewVariable(document, input);
                variable.outOfRange = input.OutOfRange;
                document.inputs.Add(variable);
            }

            foreach (var output in system.Outputs)
            {
                var variable = NewVariable(document, output);
                variable.lockRange = output.ClampToRange;
                variable.aggregation = output.Aggregation.Name;
                variable.defuzzifier = output.Defuzzifier.Name;
                variable.defaultValue = output.DefaultValue;
                if (output.Defuzzifier.Integration is Integration integration)
                {
                    variable.integration = integration.Kind;
                    variable.resolution = integration.Kind == IntegrationKind.Auto || integration.Kind == IntegrationKind.Exact ? 100 : integration.Resolution;
                }

                document.outputs.Add(variable);
            }

            foreach (var rule in system.Rules)
            {
                var text = RuleText.SplitWeight(rule.Text, out var weight);

                // The canonical text ends with " with <weight>" exactly when the weight is not 1; keep the whole text
                // (and weight 1) should the split ever disagree with the rule, so the rule reads back the same.
                if (weight != rule.Weight && !(weight == null && rule.Weight == 1.0))
                {
                    text = rule.Text;
                    weight = 1.0;
                }

                document.rules.Add(new RuleDocument { id = document.NewId(), text = text, weight = weight ?? 1.0 });
            }

            return document;
        }

        private static VariableDocument NewVariable(ModelDocument document, Variable source)
        {
            var variable = new VariableDocument
            {
                id = document.NewId(),
                name = source.Name,
                ruleName = source.Name,
                min = source.Min,
                max = source.Max,
            };

            foreach (var term in source.Terms)
            {
                variable.terms.Add(new TermDocument
                {
                    id = document.NewId(),
                    name = term.Name,
                    ruleName = term.Name,
                    type = term.Function.TypeName,
                    parameters = term.Function.Parameters.ToArray(),
                });
            }

            return variable;
        }
    }
}
