using System;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// The model's settings: its name, the operators for and, or and implication, the aggregation and the integration
    /// of the outputs. A <c>.fll</c> file stores aggregation and integration per output; this page sets them for all
    /// and shows "Mixed" while the outputs differ.
    /// </summary>
    internal sealed class SettingsPage : VisualElement, IFocusTarget
    {
        private const string Mixed = "Mixed";
        private static readonly string[] Integrations = { "Auto", "Exact", "Midpoint", "Riemann", "Trapezoid" };

        private readonly ModelEditorView _view;
        private readonly VisualElement _modelMessages;
        private readonly TextField _name;
        private readonly VisualElement _nameMessages;
        private readonly Label _kind;
        private readonly PopupField<string> _conjunction;
        private readonly PopupField<string> _disjunction;
        private readonly PopupField<string> _implication;
        private readonly PopupField<string> _aggregation;
        private readonly PopupField<string> _integration;
        private readonly NumberField _resolution;
        private readonly VisualElement _operatorMessages;
        private readonly VisualElement _integrationMessages;
        private readonly Label _importNote;

        public SettingsPage(ModelEditorView view)
        {
            _view = view;
            AddToClassList("lotfi-page");
            Add(new Label("Settings").WithClass("lotfi-page__title"));
            _modelMessages = Messages();
            Add(_modelMessages);

            _name = Ui.NameField(text => _view.Edit("Rename Model", d => ModelEdits.SetName(d, text)));
            Add(Ui.FieldRow("Name", _name));
            _nameMessages = Messages();
            Add(_nameMessages);
            _kind = new Label().WithClass("lotfi-field-row__note");
            _kind.style.marginLeft = 0;
            Add(Ui.FieldRow("Kind", _kind));

            Add(new Label("Operators").WithClass("lotfi-section"));
            _conjunction = Ui.Popup(TermCatalog.TNorms, "Minimum", value => _view.Edit("Change Conjunction", d => ModelEdits.SetConjunction(d, value)));
            Add(Ui.FieldRow("Conjunction", _conjunction, Note("for 'and'")));
            _disjunction = Ui.Popup(TermCatalog.SNorms, "Maximum", value => _view.Edit("Change Disjunction", d => ModelEdits.SetDisjunction(d, value)));
            Add(Ui.FieldRow("Disjunction", _disjunction, Note("for 'or'")));
            _implication = Ui.Popup(TermCatalog.TNorms, "Minimum", value => _view.Edit("Change Implication", d => ModelEdits.SetImplication(d, value)));
            Add(Ui.FieldRow("Implication", _implication, Note("shapes each conclusion (Mamdani)")));
            _aggregation = Ui.Popup(TermCatalog.SNorms.Concat(new[] { Mixed }).ToList(), "Maximum", value =>
            {
                if (value != Mixed)
                {
                    _view.Edit("Change Aggregation", d => ModelEdits.SetAggregation(d, value));
                }
            });
            Add(Ui.FieldRow("Aggregation", _aggregation, Note("combines the conclusions of every output")));
            _operatorMessages = Messages();
            Add(_operatorMessages);

            Add(new Label("Defuzzification").WithClass("lotfi-section"));
            _integration = Ui.Popup(Integrations.Concat(new[] { Mixed }).ToList(), "Auto", value =>
            {
                if (value != Mixed)
                {
                    var kind = Enum.Parse<IntegrationKind>(value);
                    _view.Edit("Change Integration", d => ModelEdits.SetIntegration(d, kind, CurrentResolution(d)));
                }
            }, Describe).WithClass("lotfi-popup--wide");
            _resolution = new NumberField();
            _resolution.style.marginLeft = 6;
            _resolution.Committed += value =>
            {
                if (ModelEdits.TryGetCommonIntegration(_view.Document, out var kind, out _) && !double.IsNaN(value) && !double.IsInfinity(value))
                {
                    var samples = (int)Math.Round(Math.Min(Math.Max(value, ModelEdits.MinResolution), ModelEdits.MaxResolution));
                    _view.Edit("Change Integration", d => ModelEdits.SetIntegration(d, kind, samples));
                }
            };
            Add(Ui.FieldRow("Integration", _integration, _resolution));
            _integrationMessages = Messages();
            Add(_integrationMessages);
            _importNote = new Label().WithClass("lotfi-empty", "lotfi-message--field");
            Add(_importNote);
        }

        /// <summary>Updates the fields from the document and the latest problems.</summary>
        public void Refresh(ModelEditorView view)
        {
            var document = view.Document;
            var readOnly = view.Session.IsReadOnly;
            if (!_name.HasFocusWithin())
            {
                _name.SetValueWithoutNotify(document.name);
            }

            var system = view.Session.LastValid?.System;
            _kind.text = system == null ? "—" : $"{system.Kind}, from the defuzzifiers and the output terms";
            _conjunction.SetValueWithoutNotify(document.conjunction);
            _disjunction.SetValueWithoutNotify(document.disjunction);
            _implication.SetValueWithoutNotify(document.implication);
            _aggregation.SetValueWithoutNotify(ModelEdits.CommonAggregation(document) ?? (document.outputs.Count == 0 ? "Maximum" : Mixed));
            var common = ModelEdits.TryGetCommonIntegration(document, out var kind, out var resolution);
            var integral = document.outputs.Any(o => !o.IsWeighted);
            _integration.SetValueWithoutNotify(common ? kind.ToString() : integral ? Mixed : "Auto");
            _integration.SetEnabled(!readOnly && integral);
            var sampled = common && kind != IntegrationKind.Auto && kind != IntegrationKind.Exact;
            _resolution.style.display = sampled ? DisplayStyle.Flex : DisplayStyle.None;
            _resolution.SetNumber(resolution);
            foreach (var field in new VisualElement[] { _name, _conjunction, _disjunction, _implication, _aggregation, _resolution })
            {
                field.SetEnabled(!readOnly);
            }

            var problems = view.Problems?.Problems ?? Array.Empty<Problem>();
            Ui.ShowProblems(null, _modelMessages, problems.Where(p => p.Target.Kind == TargetKind.Model || (p.Target.Kind == TargetKind.Settings && p.Target.Field == Field.None)));
            Ui.ShowProblems(_name, _nameMessages, problems.Where(p => p.Target.Equals(Target.Setting(Field.Name))));
            Ui.ShowProblems(_conjunction, null, problems.Where(p => p.Target.Equals(Target.Setting(Field.Conjunction))));
            Ui.ShowProblems(_disjunction, null, problems.Where(p => p.Target.Equals(Target.Setting(Field.Disjunction))));
            Ui.ShowProblems(_implication, null, problems.Where(p => p.Target.Equals(Target.Setting(Field.Implication))));
            Ui.ShowProblems(_aggregation, null, problems.Where(p => p.Target.Equals(Target.Setting(Field.Aggregation))));
            Ui.ShowProblems(null, _operatorMessages, problems.Where(p => p.Target.Kind == TargetKind.Settings && (p.Target.Field == Field.Conjunction || p.Target.Field == Field.Disjunction || p.Target.Field == Field.Implication || p.Target.Field == Field.Aggregation)));
            Ui.ShowProblems(_integration, _integrationMessages, problems.Where(p => p.Target.Equals(Target.Setting(Field.Integration))));

            var importer = AssetImporter.GetAtPath(view.Session.AssetPath) as FuzzyModelImporter;
            var mode = importer?.IntegrationMode ?? FuzzyIntegrationMode.AsWritten;
            _importNote.text = mode == FuzzyIntegrationMode.AsWritten
                ? string.Empty
                : $"The import settings of this file replace the integration with {mode}: assets and Fuzzy Brains use that; this editor and its Try it show the file as written.";
            _importNote.style.display = _importNote.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <inheritdoc />
        public void Focus(Target target)
        {
            VisualElement field = target.Field switch
            {
                Field.Conjunction => _conjunction,
                Field.Disjunction => _disjunction,
                Field.Implication => _implication,
                Field.Aggregation => _aggregation,
                Field.Integration => _integration,
                _ => _name,
            };
            field.Focus();
        }

        private static VisualElement Messages() => new VisualElement { style = { display = DisplayStyle.None } }.WithClass("lotfi-message--field");

        private static Label Note(string text) => new Label(text).WithClass("lotfi-field-row__note");

        private static string Describe(string kind) => kind switch
        {
            "Auto" => "Auto (exact when possible)",
            "Exact" => "Exact",
            "Midpoint" => "Midpoint samples (FuzzyLite)",
            "Riemann" => "Riemann sum (MATLAB)",
            "Trapezoid" => "Trapezoid rule (scikit-fuzzy)",
            _ => kind,
        };

        private static int CurrentResolution(ModelDocument document) =>
            document.outputs.FirstOrDefault(o => !o.IsWeighted)?.resolution ?? 100;
    }
}
