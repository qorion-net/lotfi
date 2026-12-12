using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// The page of a variable: its name and range, the settings of its kind (inputs: what happens out of range; outputs:
    /// defuzzifier, default value, lock range), the plot of its terms and the table of terms with their type and named
    /// parameters.
    /// </summary>
    internal sealed class VariablePage : VisualElement, IFocusTarget
    {
        private static readonly string[] Policies = { "Clamp", "Allow", "Throw" };

        private readonly ModelEditorView _view;
        private readonly Label _title;
        private readonly Label _subtitle;
        private readonly VisualElement _variableMessages;
        private readonly TextField _name;
        private readonly VisualElement _nameMessages;
        private readonly NumberField _min;
        private readonly NumberField _max;
        private readonly VisualElement _rangeFields;
        private readonly VisualElement _rangeMessages;
        private readonly VisualElement _inputSettings;
        private readonly PopupField<string> _outOfRange;
        private readonly VisualElement _outputSettings;
        private readonly PopupField<string> _defuzzifier;
        private readonly VisualElement _defuzzifierMessages;
        private readonly NumberField _default;
        private readonly VisualElement _defaultMessages;
        private readonly Toggle _lockRange;
        private readonly VariablePlot _plot;
        private readonly VisualElement _terms;
        private readonly Button _addTerm;
        private readonly Dictionary<int, TermRow> _rows = new Dictionary<int, TermRow>();
        private string _structure;
        private int _variableId;

        public VariablePage(ModelEditorView view)
        {
            _view = view;
            AddToClassList("lotfi-page");
            var titleRow = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
            _title = new Label().WithClass("lotfi-page__title");
            _subtitle = new Label().WithClass("lotfi-page__title", "lotfi-page__subtitle");
            titleRow.Add(_title);
            titleRow.Add(_subtitle);
            Add(titleRow);
            _variableMessages = new VisualElement();
            Add(_variableMessages);

            _name = Ui.NameField(text => EditVariable("Rename Variable", (d, id) => ModelEdits.RenameVariable(d, id, text)));
            Add(Ui.FieldRow("Name", _name));
            _nameMessages = Messages();
            Add(_nameMessages);

            _min = new NumberField();
            _max = new NumberField();
            _min.Committed += value => EditVariable("Change Range", (d, id) => ModelEdits.SetRange(d, id, value, d.FindVariable(id).max));
            _max.Committed += value => EditVariable("Change Range", (d, id) => ModelEdits.SetRange(d, id, d.FindVariable(id).min, value));
            _rangeFields = Ui.FieldRow("Range", _min, new Label("to").WithClass("lotfi-field-row__between"), _max);
            Add(_rangeFields);
            _rangeMessages = Messages();
            Add(_rangeMessages);

            _outOfRange = Ui.Popup(Policies, "Clamp", value => EditVariable("Change Out-of-Range Policy", (d, id) => ModelEdits.SetOutOfRange(d, id, (OutOfRangePolicy)Array.IndexOf(Policies, value))), Describe);
            _inputSettings = Ui.FieldRow("Out of range", _outOfRange);
            _inputSettings.tooltip = "What the input does with a value outside its range: clamp it (lock-range), use it as given, or throw.";
            Add(_inputSettings);

            _outputSettings = new VisualElement();
            _defuzzifier = Ui.Popup(TermCatalog.Defuzzifiers, "Centroid", value => EditVariable("Change Defuzzifier", (d, id) => ModelEdits.SetDefuzzifier(d, id, value)));
            _outputSettings.Add(Ui.FieldRow("Defuzzifier", _defuzzifier));
            _defuzzifierMessages = Messages();
            _outputSettings.Add(_defuzzifierMessages);
            _default = new NumberField();
            _default.Committed += value => EditVariable("Change Default Value", (d, id) => ModelEdits.SetDefault(d, id, value));
            var defaultRow = Ui.FieldRow("Default", _default, new Label("when no rule fires (nan allowed)").WithClass("lotfi-field-row__note"));
            _outputSettings.Add(defaultRow);
            _defaultMessages = Messages();
            _outputSettings.Add(_defaultMessages);
            _lockRange = new Toggle().WithClass("lotfi-toggle");
            _lockRange.RegisterValueChangedCallback(evt =>
            {
                evt.StopPropagation();
                EditVariable("Change Lock Range", (d, id) => ModelEdits.SetLockRange(d, id, evt.newValue));
            });
            _outputSettings.Add(Ui.FieldRow("Lock range", _lockRange, new Label("clamp the output value to the range").WithClass("lotfi-field-row__note")));
            Add(_outputSettings);

            _plot = new VariablePlot();
            _plot.TermClicked += term => _view.Select(ModelSelection.Variable(_variableId, term));
            _plot.DragStarted += () => _view.Session?.BeginGesture();
            _plot.HandleDragged += (term, parameter, x, snap) => _view.Edit("Drag Term Handle", d => ModelEdits.DragHandle(d, term, parameter, x, snap));
            _plot.DragEnded += () => _view.Session?.EndGesture();
            Add(_plot);

            var header = new VisualElement().WithClass("lotfi-table__header");
            header.Add(new Label().WithClass("lotfi-col-marker"));
            header.Add(new Label("Term").WithClass("lotfi-col-name"));
            header.Add(new Label("Type").WithClass("lotfi-col-type"));
            header.Add(new Label("Parameters").WithClass("lotfi-col-parameters"));
            header.Add(new Label().WithClass("lotfi-col-remove"));
            Add(header);
            _terms = new VisualElement();
            Add(_terms);
            _addTerm = new Button(AddTerm) { text = "Add Term", tooltip = "Add a triangle in the widest gap between the terms" }.WithClass("lotfi-add-button");
            Add(_addTerm);
        }

        /// <summary>The plot, for tests.</summary>
        public VariablePlot Plot => _plot;

        /// <summary>The name field, for tests.</summary>
        public TextField NameField => _name;

        /// <summary>The Add Term button, for tests.</summary>
        public Button AddTermButton => _addTerm;

        /// <summary>The name field of a term's row, for tests.</summary>
        public TextField TermNameField(int termId) => _rows.TryGetValue(termId, out var row) ? row.Name : null;

        /// <summary>The parameter fields of a term's row, for tests.</summary>
        public IReadOnlyList<NumberField> ParameterFields(int termId) => _rows.TryGetValue(termId, out var row) ? row.Parameters : Array.Empty<NumberField>();

        /// <summary>Updates the page from the document and the latest problems.</summary>
        public void Refresh(ModelEditorView view)
        {
            var document = view.Document;
            var selection = view.Selection;
            var variable = document.FindVariable(selection.variableId);
            if (variable == null)
            {
                return;
            }

            _variableId = variable.id;
            var isInput = document.IsInput(variable.id);
            var readOnly = view.Session.IsReadOnly;
            var inputCount = document.inputs.Count;
            var structure = string.Join(";", new[] { variable.id.ToString(CultureInfo.InvariantCulture), isInput ? "i" : "o", readOnly ? "r" : "w", string.Join(",", document.inputs.Select(v => v.name)) }
                .Concat(variable.terms.Select(t => $"{t.id}:{t.type}:{t.parameters.Length}")));
            if (structure != _structure)
            {
                _structure = structure;
                RebuildTerms(document, variable);
            }

            _title.text = variable.name.Length > 0 ? variable.name : "(unnamed)";
            _subtitle.text = isInput ? "Input" : "Output";
            if (!_name.HasFocusWithin())
            {
                _name.SetValueWithoutNotify(variable.name);
            }

            _min.SetNumber(variable.min);
            _max.SetNumber(variable.max);
            _inputSettings.style.display = isInput ? DisplayStyle.Flex : DisplayStyle.None;
            _outputSettings.style.display = isInput ? DisplayStyle.None : DisplayStyle.Flex;
            _outOfRange.SetValueWithoutNotify(Policies[(int)variable.outOfRange]);
            _defuzzifier.SetValueWithoutNotify(variable.defuzzifier);
            _default.SetNumber(variable.defaultValue);
            _lockRange.SetValueWithoutNotify(variable.lockRange);
            _addTerm.style.display = readOnly ? DisplayStyle.None : DisplayStyle.Flex;
            SetEnabled(true);
            foreach (var field in new VisualElement[] { _name, _min, _max, _outOfRange, _defuzzifier, _default, _lockRange })
            {
                field.SetEnabled(!readOnly);
            }

            _plot.SetVariable(variable, inputCount, selection.termId);
            for (var t = 0; t < variable.terms.Count; t++)
            {
                var term = variable.terms[t];
                if (_rows.TryGetValue(term.id, out var row))
                {
                    row.Update(term, selection.termId == term.id, inputCount);
                }
            }

            RefreshProblems(view, variable);
        }

        /// <inheritdoc />
        public void Focus(Target target)
        {
            if (target.Kind == TargetKind.Term && _rows.TryGetValue(target.TermId, out var row))
            {
                var field = target.Field == Field.Parameters && row.Parameters.Count > 0 ? (VisualElement)row.Parameters[0]
                    : target.Field == Field.Type ? row.Type
                    : row.Name;
                field.Focus();
                if (field is TextField text)
                {
                    text.SelectAll();
                }

                return;
            }

            switch (target.Field)
            {
                case Field.Range:
                    _min.Focus();
                    break;
                case Field.Defuzzifier:
                    _defuzzifier.Focus();
                    break;
                case Field.Default:
                    _default.Focus();
                    break;
                case Field.OutOfRange:
                    _outOfRange.Focus();
                    break;
                default:
                    _name.Focus();
                    _name.SelectAll();
                    break;
            }
        }

        private static VisualElement Messages() => new VisualElement { style = { display = DisplayStyle.None } }.WithClass("lotfi-message--field");

        private static string Describe(string policy) => policy switch
        {
            "Clamp" => "Clamp (lock-range)",
            "Allow" => "Allow",
            _ => "Throw",
        };

        private void RefreshProblems(ModelEditorView view, VariableDocument variable)
        {
            var problems = view.Problems?.Problems ?? Array.Empty<Problem>();
            var mine = problems.Where(p => (p.Target.Kind == TargetKind.Variable || p.Target.Kind == TargetKind.Term) && p.Target.Id == variable.id).ToList();
            Ui.ShowProblems(null, _variableMessages, mine.Where(p => p.Target.Kind == TargetKind.Variable && p.Target.Field == Field.None));
            Ui.ShowProblems(_name, _nameMessages, mine.Where(p => p.Target.Kind == TargetKind.Variable && p.Target.Field == Field.Name));
            Ui.ShowProblems(_rangeFields, _rangeMessages, mine.Where(p => p.Target.Kind == TargetKind.Variable && p.Target.Field == Field.Range));
            Ui.ShowProblems(_defuzzifier, _defuzzifierMessages, mine.Where(p => p.Target.Kind == TargetKind.Variable && p.Target.Field == Field.Defuzzifier));
            Ui.ShowProblems(_default, _defaultMessages, mine.Where(p => p.Target.Kind == TargetKind.Variable && p.Target.Field == Field.Default));
            foreach (var row in _rows.Values)
            {
                row.ShowProblems(mine.Where(p => p.Target.Kind == TargetKind.Term && p.Target.TermId == row.Id).ToList());
            }
        }

        private void RebuildTerms(ModelDocument document, VariableDocument variable)
        {
            _terms.Clear();
            _rows.Clear();
            var readOnly = _view.Session.IsReadOnly;
            for (var t = 0; t < variable.terms.Count; t++)
            {
                var row = new TermRow(this, variable.terms[t], t, document, readOnly);
                _rows[row.Id] = row;
                _terms.Add(row);
            }
        }

        private void EditVariable(string undoName, Action<ModelDocument, int> edit)
        {
            var id = _variableId;
            _view.Edit(undoName, d =>
            {
                if (d.FindVariable(id) != null)
                {
                    edit(d, id);
                }
            });
        }

        private void AddTerm()
        {
            TermDocument added = null;
            var id = _variableId;
            _view.Edit("Add Term", d => added = ModelEdits.AddTerm(d, id));
            if (added != null)
            {
                _view.Select(ModelSelection.Variable(id, added.id));
                _view.RequestFocus(Target.Term(id, added.id, Field.Name));
            }
        }

        /// <summary>A row of the terms table: colour marker, name, type, named parameters, remove.</summary>
        private sealed class TermRow : VisualElement
        {
            private readonly VariablePage _page;
            private readonly VisualElement _parametersCell;
            private readonly VisualElement _messages;
            private readonly List<NumberField> _parameters = new List<NumberField>();
            private NumberField _height;

            public TermRow(VariablePage page, TermDocument term, int index, ModelDocument document, bool readOnly)
            {
                _page = page;
                Id = term.id;
                AddToClassList("lotfi-table__row");
                var cells = new VisualElement().WithClass("lotfi-table__cells");
                var marker = new VisualElement().WithClass("lotfi-col-marker");
                marker.Add(Ui.Swatch(index));
                cells.Add(marker);
                Name = Ui.NameField(text => page._view.Edit("Rename Term", d => ModelEdits.RenameTerm(d, Id, text))).WithClass("lotfi-col-name");
                cells.Add(Name);
                Type = Ui.Popup(TermCatalog.Types.Select(t => t.Name).ToList(), term.type, value => page._view.Edit("Change Term Type", d => ModelEdits.SetTermType(d, Id, value))).WithClass("lotfi-col-type");
                cells.Add(Type);
                _parametersCell = new VisualElement().WithClass("lotfi-col-parameters");
                cells.Add(_parametersCell);
                var remove = new VisualElement().WithClass("lotfi-col-remove");
                if (!readOnly)
                {
                    remove.Add(Ui.IconButton("Toolbar Minus", "Remove the term (rules that use it stay and report it)", () => page._view.Edit("Remove Term", d => ModelEdits.RemoveTerm(d, Id))));
                }

                cells.Add(remove);
                Add(cells);
                _messages = new VisualElement { style = { display = DisplayStyle.None, marginLeft = 24 } };
                Add(_messages);
                BuildParameters(term, document, readOnly);
                Name.SetEnabled(!readOnly);
                Type.SetEnabled(!readOnly);

                // Clicking or focusing anything in the row selects its term.
                RegisterCallback<PointerDownEvent>(_ => SelectTerm(), TrickleDown.TrickleDown);
                RegisterCallback<FocusInEvent>(_ => SelectTerm());
            }

            public int Id { get; }

            public TextField Name { get; }

            public PopupField<string> Type { get; }

            public List<NumberField> Parameters => _parameters;

            public void Update(TermDocument term, bool selected, int inputCount)
            {
                EnableInClassList("lotfi-table__row--selected", selected);
                if (!Name.HasFocusWithin())
                {
                    Name.SetValueWithoutNotify(term.name);
                }

                Type.SetValueWithoutNotify(term.type);
                var type = TermCatalog.Find(term.type);
                var count = type == null ? term.parameters.Length : Math.Min(term.parameters.Length, TermCatalog.ShapeCount(type, term.parameters.Length, inputCount));
                for (var i = 0; i < _parameters.Count; i++)
                {
                    _parameters[i].SetNumber(i < count ? term.parameters[i] : 0);
                }

                _height?.SetNumber(TermCatalog.Height(term, inputCount));
            }

            public void ShowProblems(List<Problem> problems)
            {
                Ui.ShowProblems(Name, null, problems.Where(p => p.Target.Field == Field.Name));
                Ui.ShowProblems(Type, null, problems.Where(p => p.Target.Field == Field.Type));
                Ui.ShowProblems(_parametersCell, null, problems.Where(p => p.Target.Field == Field.Parameters || p.Target.Field == Field.None));
                Ui.ShowProblems(null, _messages, problems);
            }

            private void SelectTerm()
            {
                var selection = _page._view.Selection;
                if (selection.termId != Id)
                {
                    _page._view.Select(ModelSelection.Variable(_page._variableId, Id));
                }
            }

            private void BuildParameters(TermDocument term, ModelDocument document, bool readOnly)
            {
                var type = TermCatalog.Find(term.type);
                var inputCount = document.inputs.Count;
                var names = new List<string>();
                if (type == null)
                {
                    names.AddRange(term.parameters.Select((_, i) => "p" + (i + 1).ToString(CultureInfo.InvariantCulture)));
                }
                else
                {
                    switch (type.Layout)
                    {
                        case TermLayout.Shape:
                        case TermLayout.Constant:
                            names.AddRange(type.ParameterNames);
                            break;
                        case TermLayout.Discrete:
                            for (var i = 0; i < term.parameters.Length / 2; i++)
                            {
                                var n = (i + 1).ToString(CultureInfo.InvariantCulture);
                                names.Add("x" + n);
                                names.Add("y" + n);
                            }

                            break;
                        case TermLayout.Linear:
                            names.AddRange(document.inputs.Select(v => v.name));
                            names.Add("constant");
                            break;
                    }
                }

                for (var i = 0; i < names.Count; i++)
                {
                    var index = i;
                    var field = new NumberField();
                    field.Committed += value => _page._view.Edit("Change Term Parameter", d => ModelEdits.SetParameter(d, Id, index, value));
                    field.SetEnabled(!readOnly);
                    _parameters.Add(field);
                    _parametersCell.Add(Parameter(names[i], field));
                }

                if (type != null && type.HasHeight)
                {
                    _height = new NumberField();
                    _height.Committed += value => _page._view.Edit("Change Term Height", d => ModelEdits.SetHeight(d, Id, value));
                    _height.SetEnabled(!readOnly);
                    _parametersCell.Add(Parameter("height", _height));
                }

                if (type?.Layout == TermLayout.Discrete && !readOnly)
                {
                    _parametersCell.Add(Ui.IconButton("Toolbar Plus", "Add a point", () => _page._view.Edit("Add Point", d => ModelEdits.AddDiscretePoint(d, Id))));
                    if (term.parameters.Length / 2 > 1)
                    {
                        var last = (term.parameters.Length / 2) - 1;
                        _parametersCell.Add(Ui.IconButton("Toolbar Minus", "Remove the last point", () => _page._view.Edit("Remove Point", d => ModelEdits.RemoveDiscretePoint(d, Id, last))));
                    }
                }

                Update(term, false, inputCount);
            }

            private static VisualElement Parameter(string name, NumberField field)
            {
                var parameter = new VisualElement().WithClass("lotfi-parameter");
                parameter.Add(new Label(name).WithClass("lotfi-parameter__label"));
                parameter.Add(field);
                return parameter;
            }
        }
    }
}
