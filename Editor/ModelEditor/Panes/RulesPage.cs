using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// The rules, one row each in order: the rule in the library's rule language, its weight, its activation at the Try
    /// it inputs, and remove. Rows reorder by dragging their grip; a rule with a problem shows the parser's message
    /// under it, with the caret at the position. Enter in the last row adds a row.
    /// </summary>
    internal sealed class RulesPage : VisualElement, IFocusTarget
    {
        private const float DragThreshold = 4f;

        private readonly ModelEditorView _view;
        private readonly VisualElement _rows;
        private readonly Button _add;
        private readonly VisualElement _dropLine;
        private readonly Dictionary<int, RuleRow> _byId = new Dictionary<int, RuleRow>();
        private readonly VisualElement _pageMessages;
        private string _structure;
        private int _dragged;
        private Vector2 _dragStart;
        private bool _dragging;

        public RulesPage(ModelEditorView view)
        {
            _view = view;
            AddToClassList("lotfi-page");
            Add(new Label("Rules").WithClass("lotfi-page__title"));
            _pageMessages = new VisualElement { style = { display = DisplayStyle.None } };
            Add(_pageMessages);
            var header = new VisualElement().WithClass("lotfi-table__header");
            header.Add(new Label().WithClass("lotfi-col-handle"));
            header.Add(new Label("#").WithClass("lotfi-col-number"));
            header.Add(new Label("Rule").WithClass("lotfi-col-rule"));
            header.Add(new Label("Weight").WithClass("lotfi-col-weight"));
            header.Add(new Label("Activation").WithClass("lotfi-col-activation"));
            header.Add(new Label().WithClass("lotfi-col-remove"));
            Add(header);
            _rows = new VisualElement();
            Add(_rows);
            _dropLine = new VisualElement().WithClass("lotfi-table__drop");
            _add = new Button(() => AddRule(-1)) { text = "Add Rule" }.WithClass("lotfi-add-button");
            Add(_add);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
        }

        /// <summary>The text field of a rule, for tests.</summary>
        public TextField TextField(int ruleId) => _byId.TryGetValue(ruleId, out var row) ? row.Text : null;

        /// <summary>The message area of a rule, for tests.</summary>
        public VisualElement MessagesOf(int ruleId) => _byId.TryGetValue(ruleId, out var row) ? row.Messages : null;

        /// <summary>The Add Rule button, for tests.</summary>
        public Button AddButton => _add;

        /// <summary>Updates the rows from the document and the latest problems.</summary>
        public void Refresh(ModelEditorView view)
        {
            var document = view.Document;
            var readOnly = view.Session.IsReadOnly;
            var structure = (readOnly ? "r" : "w") + string.Join(",", document.rules.Select(r => r.id));
            if (structure != _structure)
            {
                _structure = structure;
                _rows.Clear();
                _byId.Clear();
                foreach (var rule in document.rules)
                {
                    var row = new RuleRow(this, rule.id, readOnly);
                    _byId[rule.id] = row;
                    _rows.Add(row);
                }

                _rows.Add(_dropLine);
            }

            _add.style.display = readOnly ? DisplayStyle.None : DisplayStyle.Flex;
            var problems = view.Problems?.Problems ?? Array.Empty<Problem>();
            Ui.ShowProblems(null, _pageMessages, problems.Where(p => p.Target.Kind == TargetKind.Rules));
            for (var r = 0; r < document.rules.Count; r++)
            {
                var rule = document.rules[r];
                var row = _byId[rule.id];
                row.Update(rule, r + 1, view.Selection.ruleId == rule.id);
                row.ShowProblems(problems.Where(p => p.Target.Kind == TargetKind.Rule && p.Target.Id == rule.id).ToList());
            }

            RefreshActivations(view);
        }

        /// <summary>Shows each rule's activation at the Try it inputs (in the last valid model).</summary>
        public void RefreshActivations(ModelEditorView view)
        {
            var explanation = view.Explain();
            var ids = view.Session?.LastValid?.RuleIds ?? Array.Empty<int>();
            var colors = PlotColors.Current;
            foreach (var row in _byId.Values)
            {
                var index = Array.IndexOf(ids.ToArray(), row.Id);
                if (explanation == null || index < 0 || index >= explanation.Rules.Count)
                {
                    row.SetActivation(double.NaN, colors.Series(0));
                    continue;
                }

                row.SetActivation(explanation.Rules[index].Activation, ConsequentColor(view, explanation.Rules[index].Rule, colors));
            }
        }

        /// <inheritdoc />
        public void Focus(Target target)
        {
            if (target.Kind == TargetKind.Rule && _byId.TryGetValue(target.Id, out var row))
            {
                if (target.Field == Field.Weight)
                {
                    row.Weight.Focus();
                }
                else
                {
                    row.Text.Focus();
                }
            }
        }

        /// <summary>The series colour of a rule's first consequent term in its output, as in Try it.</summary>
        public static Color ConsequentColor(ModelEditorView view, Rule rule, PlotColors colors)
        {
            var system = view.Session?.LastValid?.System;
            if (system == null || rule.Consequents.Count == 0)
            {
                return colors.Series(0);
            }

            var consequent = rule.Consequents[0];
            var output = system.Outputs.IndexOf(consequent.VariableName);
            return output < 0 ? colors.Series(0) : colors.Series(Math.Max(0, system.Outputs[output].Terms.IndexOf(consequent.TermName)));
        }

        private void AddRule(int index)
        {
            RuleDocument added = null;
            _view.Edit("Add Rule", d => added = ModelEdits.AddRule(d, index));
            if (added != null)
            {
                _view.Select(ModelSelection.Rules(added.id));
                _view.RequestFocus(Target.Rule(added.id));
            }
        }

        private void BeginDrag(int ruleId, Vector2 position, int pointerId)
        {
            _dragged = ruleId;
            _dragStart = position;
            _dragging = false;
            this.CapturePointer(pointerId);
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (_dragged == 0)
            {
                return;
            }

            if (!_dragging && Vector2.Distance(evt.position, _dragStart) > DragThreshold)
            {
                _dragging = true;
            }

            if (_dragging)
            {
                var index = DropIndex(evt.position);
                var rules = _view.Document.rules;
                if (rules.Count == 0)
                {
                    return;
                }

                var anchor = index < rules.Count ? _byId[rules[index].id] : _byId[rules[rules.Count - 1].id];
                _dropLine.style.position = Position.Absolute;
                _dropLine.style.left = 0;
                _dropLine.style.right = 0;
                _dropLine.style.top = (index < rules.Count ? anchor.layout.yMin : anchor.layout.yMax) - 1f;
                _dropLine.style.display = DisplayStyle.Flex;
            }
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (_dragged == 0)
            {
                return;
            }

            this.ReleasePointer(evt.pointerId);
            var id = _dragged;
            _dragged = 0;
            _dropLine.style.display = DisplayStyle.None;
            if (!_dragging)
            {
                return;
            }

            _dragging = false;
            var rules = _view.Document.rules;
            var from = rules.FindIndex(r => r.id == id);
            var index = DropIndex(evt.position);
            var to = index > from ? index - 1 : index;
            if (from >= 0 && to != from)
            {
                _view.Edit("Move Rule", d => ModelEdits.MoveRule(d, id, to));
            }
        }

        private int DropIndex(Vector2 position)
        {
            var rules = _view.Document.rules;
            for (var i = 0; i < rules.Count; i++)
            {
                if (position.y < _byId[rules[i].id].worldBound.center.y)
                {
                    return i;
                }
            }

            return rules.Count;
        }

        /// <summary>A rule row: grip, number, text, weight, activation, remove; the problems below.</summary>
        private sealed class RuleRow : VisualElement
        {
            private readonly RulesPage _page;
            private readonly Label _number;
            private readonly VisualElement _bar;
            private readonly VisualElement _fill;
            private readonly Label _activation;

            public RuleRow(RulesPage page, int id, bool readOnly)
            {
                _page = page;
                Id = id;
                AddToClassList("lotfi-table__row");
                var cells = new VisualElement().WithClass("lotfi-table__cells");
                var handle = new VisualElement { tooltip = "Drag to reorder" }.WithClass("lotfi-col-handle");
                handle.Add(new VisualElement().WithClass("lotfi-grip"));
                if (!readOnly)
                {
                    handle.RegisterCallback<PointerDownEvent>(evt =>
                    {
                        if (evt.button == 0)
                        {
                            page._view.Select(ModelSelection.Rules(Id));
                            page.BeginDrag(Id, evt.position, evt.pointerId);
                            evt.StopPropagation();
                        }
                    });
                }

                cells.Add(handle);
                _number = new Label().WithClass("lotfi-col-number");
                cells.Add(_number);
                Text = new TextField { isDelayed = true }.WithClass("lotfi-col-rule", "lotfi-rule-text");
                Text.RegisterValueChangedCallback(evt =>
                {
                    evt.StopPropagation();
                    page._view.Edit("Edit Rule", d => ModelEdits.SetRuleText(d, Id, evt.newValue));
                });
                Text.RegisterCallback<KeyDownEvent>(OnTextKeyDown, TrickleDown.TrickleDown);
                Text.SetEnabled(!readOnly);
                Ui.Mono(Text);
                cells.Add(Text);
                Weight = new NumberField().WithClass("lotfi-col-weight");
                Weight.Committed += value => page._view.Edit("Change Rule Weight", d => ModelEdits.SetRuleWeight(d, Id, value));
                Weight.SetEnabled(!readOnly);
                cells.Add(Weight);
                var activation = new VisualElement().WithClass("lotfi-col-activation");
                _bar = new VisualElement().WithClass("lotfi-bar");
                _fill = new VisualElement().WithClass("lotfi-bar__fill");
                _bar.Add(_fill);
                _activation = new Label().WithClass("lotfi-bar__value");
                activation.Add(_bar);
                activation.Add(_activation);
                cells.Add(activation);
                var remove = new VisualElement().WithClass("lotfi-col-remove");
                if (!readOnly)
                {
                    remove.Add(Ui.IconButton("Toolbar Minus", "Remove the rule", () => page._view.Edit("Remove Rule", d => ModelEdits.RemoveRule(d, Id))));
                }

                cells.Add(remove);
                Add(cells);
                Messages = new VisualElement { style = { display = DisplayStyle.None } }.WithClass("lotfi-rule-row__message");
                Add(Messages);
                RegisterCallback<PointerDownEvent>(_ => Select(), TrickleDown.TrickleDown);
                RegisterCallback<FocusInEvent>(_ => Select());
            }

            public int Id { get; }

            public TextField Text { get; }

            public NumberField Weight { get; }

            public VisualElement Messages { get; }

            public void Update(RuleDocument rule, int number, bool selected)
            {
                _number.text = number.ToString(CultureInfo.InvariantCulture);
                EnableInClassList("lotfi-table__row--selected", selected);
                if (!Text.HasFocusWithin())
                {
                    Text.SetValueWithoutNotify(rule.text);
                }

                // A long rule does not fit its field; the tooltip shows all of it.
                Text.tooltip = rule.text;

                Weight.SetNumber(rule.weight);
            }

            public void ShowProblems(List<Problem> problems)
            {
                Ui.ShowProblems(Text, null, problems.Where(p => p.Target.Field != Field.Weight));
                Ui.ShowProblems(Weight, null, problems.Where(p => p.Target.Field == Field.Weight));
                Ui.ShowProblems(null, Messages, problems);
            }

            public void SetActivation(double activation, Color color)
            {
                var known = !double.IsNaN(activation);
                _fill.style.width = new Length(known ? (float)(100.0 * Math.Min(Math.Max(activation, 0), 1)) : 0f, LengthUnit.Percent);
                _fill.style.backgroundColor = color;
                _activation.text = known ? OutputPlot.Short(activation) : string.Empty;
                _bar.style.opacity = known ? 1f : 0.4f;
            }

            private void Select()
            {
                if (_page._view.Selection.ruleId != Id)
                {
                    _page._view.Select(ModelSelection.Rules(Id));
                }
            }

            private void OnTextKeyDown(KeyDownEvent evt)
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter)
                {
                    return;
                }

                var rules = _page._view.Document.rules;
                if (rules.Count > 0 && rules[rules.Count - 1].id == Id)
                {
                    // Enter in the last row commits the rule (the delayed field does that first) and starts a new one.
                    _page.schedule.Execute(() => _page.AddRule(-1));
                }
            }
        }
    }
}
