using System;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;

namespace Lotfi.Unity.Editor
{
    /// <summary>
    /// The inspector body shared by <see cref="FuzzySystemAssetEditor"/> and <see cref="FuzzyBrainEditor"/>: a summary,
    /// the inputs (sliders and membership plots), the rules (activation bars) and the outputs (aggregated sets).
    /// </summary>
    internal sealed class FuzzySystemView
    {
        private const float RuleHeight = 18f;

        // Profiler markers of the sections, for the Profiler window and the test project's performance probe.
        private static readonly ProfilerMarker InputsMarker = new ProfilerMarker("FuzzySystemView.Inputs");
        private static readonly ProfilerMarker RulesMarker = new ProfilerMarker("FuzzySystemView.Rules");
        private static readonly ProfilerMarker OutputsMarker = new ProfilerMarker("FuzzySystemView.Outputs");

        private readonly OutlineCache _outlines = new OutlineCache();
        private FuzzySystem _system;
        private bool _showInputs = true;
        private bool _showRules = true;
        private bool _showOutputs = true;

        /// <summary>Points the view at a system, dropping cached outlines when it changes.</summary>
        public void Bind(FuzzySystem system)
        {
            if (!ReferenceEquals(system, _system))
            {
                _system = system;
                _outlines.Clear();
            }
        }

        /// <summary>The middle of every input's range, in declared order.</summary>
        public static double[] Midpoints(FuzzySystem system)
        {
            var values = new double[system.Inputs.Count];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = 0.5 * (system.Inputs[i].Min + system.Inputs[i].Max);
            }

            return values;
        }

        /// <summary>Kind, size and the defuzzification of every output.</summary>
        public static void DrawSummary(FuzzySystem system)
        {
            var title = system.Name.Length > 0 ? $"{system.Kind} system '{system.Name}'" : $"{system.Kind} system";
            EditorGUILayout.LabelField(title, $"{system.Inputs.Count} inputs · {system.Outputs.Count} outputs · {system.Rules.Count} rules", EditorStyles.boldLabel);
            foreach (var output in system.Outputs)
            {
                var defuzzifier = output.Defuzzifier;
                var integration = defuzzifier.Integration == null ? string.Empty : $" · {Describe(defuzzifier.Integration)}";
                EditorGUILayout.LabelField(output.Name, $"{defuzzifier.Name}{integration}", EditorStyles.miniLabel);
            }
        }

        /// <summary>Draws a slider and a membership plot per input.</summary>
        /// <param name="system">The system.</param>
        /// <param name="values">The input values; edited in place by the sliders.</param>
        /// <param name="explanation">The evaluation to show degrees from, or <c>null</c>.</param>
        /// <returns><c>true</c> when a slider changed a value.</returns>
        public bool DrawInputs(FuzzySystem system, double[] values, Explanation explanation)
        {
            using var scope = InputsMarker.Auto();
            Bind(system);
            _showInputs = EditorGUILayout.Foldout(_showInputs, "Inputs", true);
            if (!_showInputs)
            {
                return false;
            }

            var changed = false;
            for (var i = 0; i < system.Inputs.Count; i++)
            {
                var variable = system.Inputs[i];
                EditorGUI.BeginChangeCheck();
                var value = EditorGUILayout.Slider(variable.Name, (float)values[i], (float)variable.Min, (float)variable.Max);
                if (EditorGUI.EndChangeCheck())
                {
                    values[i] = value;
                    changed = true;
                }

                var input = explanation?.Inputs[i];
                FuzzyGraphGUI.DrawVariable(FuzzyGraphGUI.ReservePlot(), variable, _outlines, input?.Value ?? values[i], input?.Degrees);
                EditorGUILayout.Space(2f);
            }

            return changed;
        }

        /// <summary>Lists the rules, with activation bars when an evaluation is given.</summary>
        public void DrawRules(FuzzySystem system, Explanation explanation)
        {
            using var scope = RulesMarker.Auto();
            Bind(system);
            _showRules = EditorGUILayout.Foldout(_showRules, $"Rules ({system.Rules.Count})", true);
            if (!_showRules)
            {
                return;
            }

            for (var r = 0; r < system.Rules.Count; r++)
            {
                var rule = system.Rules[r];
                var rect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none, GUILayout.Height(RuleHeight), GUILayout.ExpandWidth(true));
                var text = $"{r + 1}. {rule.Text}";
                if (explanation == null)
                {
                    EditorGUI.LabelField(rect, new GUIContent(text, rule.Text), EditorStyles.miniLabel);
                    continue;
                }

                var activation = explanation.Rules[r].Activation;
                var color = ConsequentColor(system, rule);
                FuzzyGraphGUI.DrawBar(new Rect(rect.x, rect.y + 1f, rect.width, rect.height - 2f), (float)activation, new Color(color.r, color.g, color.b, 0.55f), $"{FuzzyGraphGUI.Number(activation)}  {text}");
                GUI.Label(rect, new GUIContent(string.Empty, rule.Text));
            }
        }

        /// <summary>Draws every output: its value and, after an evaluation, its aggregated set and crisp value.</summary>
        public void DrawOutputs(FuzzySystem system, Explanation explanation)
        {
            using var scope = OutputsMarker.Auto();
            Bind(system);
            _showOutputs = EditorGUILayout.Foldout(_showOutputs, "Outputs", true);
            if (!_showOutputs)
            {
                return;
            }

            for (var o = 0; o < system.Outputs.Count; o++)
            {
                var variable = system.Outputs[o];
                if (explanation == null)
                {
                    EditorGUILayout.LabelField(variable.Name, EditorStyles.boldLabel);
                    FuzzyGraphGUI.DrawVariable(FuzzyGraphGUI.ReservePlot(), variable, _outlines, double.NaN, null);
                    continue;
                }

                var output = explanation.Outputs[o];
                var note = output.IsDefault ? "  (default value: no rule fired)" : string.Empty;
                EditorGUILayout.LabelField($"{variable.Name} = {FuzzyGraphGUI.Number(output.Value)}{note}", EditorStyles.boldLabel);
                FuzzyGraphGUI.DrawAggregate(FuzzyGraphGUI.ReservePlot(), variable, _outlines, output);
                EditorGUILayout.Space(2f);
            }
        }

        private static string Describe(Integration integration) => integration.Kind switch
        {
            IntegrationKind.Auto => "exact when possible (Auto)",
            IntegrationKind.Exact => "exact",
            _ => $"sampled, {integration}",
        };

        private static Color ConsequentColor(FuzzySystem system, Rule rule)
        {
            if (rule.Consequents.Count == 0)
            {
                return FuzzyGraphGUI.TermColor(0);
            }

            var consequent = rule.Consequents[0];
            var output = system.Outputs.IndexOf(consequent.VariableName);
            return output < 0 ? FuzzyGraphGUI.TermColor(0) : FuzzyGraphGUI.TermColor(Math.Max(0, system.Outputs[output].Terms.IndexOf(consequent.TermName)));
        }
    }

    /// <summary>Temporarily enables GUI controls, e.g. inside the read-only inspector of an imported asset.</summary>
    internal readonly struct ForceEnabledScope : IDisposable
    {
        private readonly bool _previous;

        /// <summary>Enables the GUI until disposed.</summary>
        public ForceEnabledScope(bool enabled)
        {
            _previous = GUI.enabled;
            GUI.enabled = enabled;
        }

        /// <summary>Restores the previous state.</summary>
        public void Dispose() => GUI.enabled = _previous;
    }
}
