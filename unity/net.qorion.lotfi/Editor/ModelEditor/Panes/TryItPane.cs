using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// Try it: a slider and a number field per input, then each output's value with its aggregated set (Mamdani) or
    /// its weighted consequents (Sugeno, Tsukamoto), then the rules that fire, strongest first. It evaluates the last
    /// valid model, so it keeps working while an edit has a problem.
    /// </summary>
    internal sealed class TryItPane : VisualElement
    {
        private readonly ModelEditorView _view;
        private readonly ScrollView _scroll;
        private readonly Label _note;
        private readonly VisualElement _inputs;
        private readonly VisualElement _outputs;
        private readonly VisualElement _rules;
        private readonly Dictionary<int, (Slider Slider, NumberField Field)> _inputRows = new Dictionary<int, (Slider, NumberField)>();
        private readonly List<(Label Value, OutputPlot Plot)> _outputRows = new List<(Label, OutputPlot)>();
        private string _structure;

        public TryItPane(ModelEditorView view)
        {
            _view = view;
            AddToClassList("lotfi-tryit");
            Add(new Label("Try it").WithClass("lotfi-column__header"));
            _scroll = Ui.VerticalScroll();
            _scroll.style.flexGrow = 1;
            var content = new VisualElement().WithClass("lotfi-tryit__content");
            _note = new Label().WithClass("lotfi-tryit__note");
            content.Add(_note);
            content.Add(new Label("Inputs").WithClass("lotfi-section"));
            _inputs = new VisualElement();
            content.Add(_inputs);
            content.Add(new Label("Outputs").WithClass("lotfi-section"));
            _outputs = new VisualElement();
            content.Add(_outputs);
            content.Add(new Label("Firing rules").WithClass("lotfi-section"));
            _rules = new VisualElement();
            content.Add(_rules);
            _scroll.Add(content);
            Add(_scroll);
        }

        /// <summary>The slider of an input, for tests.</summary>
        public Slider SliderOf(int inputId) => _inputRows.TryGetValue(inputId, out var row) ? row.Slider : null;

        /// <summary>The value label of output <paramref name="index"/>, for tests.</summary>
        public Label OutputValue(int index) => index < _outputRows.Count ? _outputRows[index].Value : null;

        /// <summary>Evaluates the last valid model and updates everything.</summary>
        public void Refresh(ModelEditorView view)
        {
            var session = view.Session;
            var valid = session?.LastValid;
            var system = valid?.System;
            var document = view.Document;
            if (system == null || document == null)
            {
                _structure = null;
                _inputs.Clear();
                _outputs.Clear();
                _rules.Clear();
                _inputRows.Clear();
                _outputRows.Clear();
                _note.text = "Try it shows the model once it has no problems.";
                _note.style.display = DisplayStyle.Flex;
                return;
            }

            var current = view.Problems;
            _note.text = current != null && !current.IsValid ? "Showing the last valid model; the current one has problems." : string.Empty;
            _note.style.display = _note.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;

            var inputIds = session.LastValidInputIds;
            var structure = string.Join(",", inputIds) + "|" + LayoutKey(system);
            if (structure != _structure)
            {
                _structure = structure;
                Build(view, system, inputIds);
            }

            var explanation = view.Explain();
            for (var i = 0; i < system.Inputs.Count && i < inputIds.Count; i++)
            {
                if (_inputRows.TryGetValue(inputIds[i], out var row))
                {
                    var value = explanation.Inputs[i].Value;
                    row.Slider.SetValueWithoutNotify((float)value);
                    row.Field.SetNumber(value);
                }
            }

            var inputValues = explanation.Inputs.Select(x => x.Value).ToList();
            for (var o = 0; o < system.Outputs.Count && o < _outputRows.Count; o++)
            {
                var output = explanation.Outputs[o];
                _outputRows[o].Value.text = "= " + OutputPlot.Short(output.Value) + (output.IsDefault ? "  (default: no rule fired)" : string.Empty);
                _outputRows[o].Plot.SetOutput(system.Outputs[o], output, inputValues);
            }

            RefreshRules(view, explanation);
        }

        /// <summary>A key that changes when the system's variables do (a new system with the same layout keeps the rows).</summary>
        private static string LayoutKey(FuzzySystem system) =>
            string.Join(",", system.Inputs.Select(v => $"{v.Name}:{v.Min.ToString("R", CultureInfo.InvariantCulture)}:{v.Max.ToString("R", CultureInfo.InvariantCulture)}"))
            + "|" + string.Join(",", system.Outputs.Select(v => v.Name));

        private void Build(ModelEditorView view, FuzzySystem system, IReadOnlyList<int> inputIds)
        {
            _inputs.Clear();
            _outputs.Clear();
            _inputRows.Clear();
            _outputRows.Clear();
            for (var i = 0; i < system.Inputs.Count && i < inputIds.Count; i++)
            {
                var variable = system.Inputs[i];
                var id = inputIds[i];
                var row = new VisualElement().WithClass("lotfi-input-row");
                row.Add(new Label(variable.Name) { tooltip = variable.Name }.WithClass("lotfi-input-row__label"));
                var slider = new Slider((float)variable.Min, (float)variable.Max).WithClass("lotfi-input-row__slider");
                var field = new NumberField();
                slider.RegisterValueChangedCallback(evt =>
                {
                    evt.StopPropagation();
                    view.SetTryValue(id, evt.newValue);
                });
                field.Committed += value =>
                {
                    if (!double.IsNaN(value))
                    {
                        view.SetTryValue(id, Math.Min(Math.Max(value, variable.Min), variable.Max));
                    }
                };
                row.Add(slider);
                row.Add(field);
                _inputs.Add(row);
                _inputRows[id] = (slider, field);
            }

            if (system.Inputs.Count == 0)
            {
                _inputs.Add(new Label("The model has no inputs.").WithClass("lotfi-empty"));
            }

            foreach (var output in system.Outputs)
            {
                var title = new VisualElement().WithClass("lotfi-output__title");
                title.Add(new Label(output.Name).WithClass("lotfi-output__name"));
                var value = new Label().WithClass("lotfi-output__value");
                title.Add(value);
                _outputs.Add(title);
                var plot = new OutputPlot();
                _outputs.Add(plot);
                _outputRows.Add((value, plot));
            }
        }

        private void RefreshRules(ModelEditorView view, Explanation explanation)
        {
            _rules.Clear();
            var colors = PlotColors.Current;
            var firing = explanation.Rules.Where(r => r.Activation > 0).OrderByDescending(r => r.Activation).ThenBy(r => r.Number).ToList();
            if (firing.Count == 0)
            {
                _rules.Add(new Label("No rule fires at these inputs.").WithClass("lotfi-empty"));
                return;
            }

            foreach (var rule in firing)
            {
                var row = new VisualElement { tooltip = $"Rule {rule.Number.ToString(CultureInfo.InvariantCulture)}: {rule.Rule.Text}" }.WithClass("lotfi-firing-row");
                var bar = new VisualElement().WithClass("lotfi-bar");
                var fill = new VisualElement().WithClass("lotfi-bar__fill");
                fill.style.width = new Length((float)(100.0 * Math.Min(1.0, rule.Activation)), LengthUnit.Percent);
                fill.style.backgroundColor = RulesPage.ConsequentColor(view, rule.Rule, colors);
                bar.Add(fill);
                row.Add(bar);
                row.Add(new Label(OutputPlot.Short(rule.Activation)).WithClass("lotfi-bar__value"));
                row.Add(new Label($"{rule.Number.ToString(CultureInfo.InvariantCulture)}. {rule.Rule.Text}").WithClass("lotfi-firing-row__text"));
                _rules.Add(row);
            }
        }
    }
}
