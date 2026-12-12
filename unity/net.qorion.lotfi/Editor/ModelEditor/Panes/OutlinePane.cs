using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// The outline: inputs, outputs, Rules and Settings. Variables are added with the + buttons or the context menu,
    /// renamed with F2 or a slow double click, and reordered by dragging within their list.
    /// </summary>
    internal sealed class OutlinePane : VisualElement
    {
        private const float DragThreshold = 4f;
        private const long SlowClickMs = 450;

        private readonly ModelEditorView _view;
        private readonly VisualElement _rows;
        private readonly Dictionary<int, VisualElement> _variableRows = new Dictionary<int, VisualElement>();
        private VisualElement _rulesRow;
        private VisualElement _settingsRow;
        private string _structure;
        private int _renaming;
        private int _pressed;
        private Vector2 _pressPosition;
        private bool _dragging;
        private bool _pressedSelected;
        private IVisualElementScheduledItem _slowClick;
        private VisualElement _dropLine;

        public OutlinePane(ModelEditorView view)
        {
            _view = view;
            AddToClassList("lotfi-outline");
            focusable = true;
            tabIndex = 0;
            _rows = new VisualElement();
            Add(_rows);
            RegisterCallback<FocusInEvent>(_ => EnableInClassList("lotfi-outline--focused", true));
            RegisterCallback<FocusOutEvent>(_ => EnableInClassList("lotfi-outline--focused", false));
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<KeyDownEvent>(OnKeyDown);
            this.AddManipulator(new ContextualMenuManipulator(evt =>
            {
                if (_view.Session?.IsReadOnly ?? true)
                {
                    return;
                }

                var variable = VariableAt(evt.target as VisualElement);
                if (variable != 0)
                {
                    _view.Select(ModelSelection.Variable(variable));
                    evt.menu.AppendAction("Rename", _ => BeginRename(variable));
                    evt.menu.AppendAction("Remove", _ => _view.Edit("Remove Variable", d => ModelEdits.RemoveVariable(d, variable)));
                    evt.menu.AppendSeparator();
                }

                evt.menu.AppendAction("Add Input", _ => AddVariable(input: true));
                evt.menu.AppendAction("Add Output", _ => AddVariable(input: false));
            }));
        }

        /// <summary>The row of a variable, for tests.</summary>
        public VisualElement RowOf(int variableId) => _variableRows.TryGetValue(variableId, out var row) ? row : null;

        /// <summary>The row of the Rules page, for tests.</summary>
        public VisualElement RulesRow => _rulesRow;

        /// <summary>The row of the Settings page, for tests.</summary>
        public VisualElement SettingsRow => _settingsRow;

        /// <summary>Updates the rows (rebuilding them when variables were added, removed or moved).</summary>
        public void Refresh(ModelEditorView view)
        {
            var document = view.Document;
            var structure = string.Join(",", document.inputs.Select(v => v.id)) + "|" + string.Join(",", document.outputs.Select(v => v.id)) + "|" + _renaming.ToString(CultureInfo.InvariantCulture);
            if (structure != _structure)
            {
                _structure = structure;
                Rebuild(document);
            }

            var selection = view.Selection;
            var problems = view.Problems?.Problems ?? Array.Empty<Problem>();
            foreach (var variable in document.AllVariables())
            {
                if (!_variableRows.TryGetValue(variable.id, out var row))
                {
                    continue;
                }

                var label = row.Q<Label>(className: "lotfi-outline__label");
                if (label != null)
                {
                    label.text = variable.name.Length > 0 ? variable.name : "(unnamed)";
                }

                row.EnableInClassList("lotfi-outline__row--selected", selection.kind == SelectionKind.Variable && selection.variableId == variable.id);
                var id = variable.id;
                SetMark(row, problems.Where(p => (p.Target.Kind == TargetKind.Variable || p.Target.Kind == TargetKind.Term) && p.Target.Id == id).ToList());
            }

            var rulesLabel = _rulesRow.Q<Label>(className: "lotfi-outline__label");
            rulesLabel.text = $"Rules ({document.rules.Count.ToString(CultureInfo.InvariantCulture)})";
            _rulesRow.EnableInClassList("lotfi-outline__row--selected", selection.kind == SelectionKind.Rules);
            SetMark(_rulesRow, problems.Where(p => p.Target.Kind == TargetKind.Rule || p.Target.Kind == TargetKind.Rules).ToList());
            _settingsRow.EnableInClassList("lotfi-outline__row--selected", selection.kind == SelectionKind.Settings);
            SetMark(_settingsRow, problems.Where(p => p.Target.Kind == TargetKind.Settings || p.Target.Kind == TargetKind.Model).ToList());
        }

        /// <summary>Replaces the row's label with a text field to rename the variable.</summary>
        public void BeginRename(int variableId)
        {
            if (_view.Session?.IsReadOnly ?? true)
            {
                return;
            }

            _renaming = variableId;
            _structure = null;
            Refresh(_view);
            var field = RowOf(variableId)?.Q<TextField>();
            if (field != null)
            {
                field.schedule.Execute(() =>
                {
                    field.Focus();
                    field.SelectAll();
                });
            }
        }

        private void Rebuild(ModelDocument document)
        {
            _rows.Clear();
            _variableRows.Clear();
            var readOnly = _view.Session?.IsReadOnly ?? true;
            _rows.Add(Header("Inputs", readOnly ? null : () => AddVariable(input: true), "Add an input variable"));
            foreach (var input in document.inputs)
            {
                _rows.Add(VariableRow(input));
            }

            _rows.Add(Header("Outputs", readOnly ? null : () => AddVariable(input: false), "Add an output variable"));
            foreach (var output in document.outputs)
            {
                _rows.Add(VariableRow(output));
            }

            _rulesRow = PageRow("Rules", ModelSelection.Rules());
            _settingsRow = PageRow("Settings", ModelSelection.Settings);
            _rows.Add(_rulesRow);
            _rows.Add(_settingsRow);
            _dropLine = new VisualElement().WithClass("lotfi-outline__drop");
            _rows.Add(_dropLine);
        }

        private static VisualElement Header(string text, Action add, string tooltip)
        {
            var header = new VisualElement().WithClass("lotfi-outline__header");
            header.Add(new Label(text).WithClass("lotfi-outline__header-label"));
            if (add != null)
            {
                header.Add(Ui.IconButton("Toolbar Plus", tooltip, add));
            }

            return header;
        }

        private VisualElement PageRow(string text, ModelSelection selection)
        {
            var row = new VisualElement().WithClass("lotfi-outline__row", "lotfi-outline__row--page");
            row.Add(new Label(text).WithClass("lotfi-outline__label"));
            row.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button == 0)
                {
                    Focus();
                    _view.Select(selection);
                }
            });
            return row;
        }

        private VisualElement VariableRow(VariableDocument variable)
        {
            var row = new VisualElement().WithClass("lotfi-outline__row");
            row.userData = variable.id;
            if (_renaming == variable.id)
            {
                var field = new TextField { value = variable.name, isDelayed = true }.WithClass("lotfi-outline__rename");
                var id = variable.id;
                var done = false;
                void Finish(bool commit)
                {
                    if (done)
                    {
                        return;
                    }

                    done = true;
                    _renaming = 0;
                    _structure = null;
                    if (commit && field.value != _view.Document?.FindVariable(id)?.name)
                    {
                        _view.Edit("Rename Variable", d => ModelEdits.RenameVariable(d, id, field.value));
                    }
                    else
                    {
                        _view.Refresh();
                    }

                    Focus();
                }

                field.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode == KeyCode.Escape)
                    {
                        Finish(commit: false);
                        evt.StopPropagation();
                    }
                    else if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                    {
                        // The delayed field commits its text on Enter before this runs.
                        field.schedule.Execute(() => Finish(commit: true));
                        evt.StopPropagation();
                    }
                });
                field.RegisterCallback<FocusOutEvent>(_ => Finish(commit: true));
                row.Add(field);
            }
            else
            {
                row.Add(new Label(variable.name).WithClass("lotfi-outline__label"));
            }

            row.RegisterCallback<PointerDownEvent>(evt => OnRowPointerDown(evt, variable.id));
            _variableRows[variable.id] = row;
            return row;
        }

        /// <summary>The id of the variable whose row contains <paramref name="element"/>, or 0.</summary>
        private static int VariableAt(VisualElement element)
        {
            for (var current = element; current != null; current = current.parent)
            {
                if (current.userData is int id)
                {
                    return id;
                }
            }

            return 0;
        }

        private static void SetMark(VisualElement row, List<Problem> problems)
        {
            var mark = row.Q(className: "lotfi-problem-mark");
            if (problems.Count == 0)
            {
                mark?.RemoveFromHierarchy();
                return;
            }

            var tooltip = string.Join("\n", problems.Select(p => p.Summary));
            if (mark == null)
            {
                row.Add(Ui.ProblemMark(tooltip));
            }
            else
            {
                mark.tooltip = tooltip;
            }
        }

        private void AddVariable(bool input)
        {
            VariableDocument added = null;
            _view.Edit(input ? "Add Input" : "Add Output", d => added = ModelEdits.AddVariable(d, input));
            if (added != null)
            {
                _view.Select(ModelSelection.Variable(added.id));
                BeginRename(added.id);
            }
        }

        private void OnRowPointerDown(PointerDownEvent evt, int variableId)
        {
            if (evt.button != 0 || _renaming == variableId)
            {
                return;
            }

            var selection = _view.Selection;
            _pressedSelected = selection.kind == SelectionKind.Variable && selection.variableId == variableId && selection.termId == 0;
            _slowClick?.Pause();
            if (evt.clickCount > 1)
            {
                // A fast double click is not a rename.
                _pressedSelected = false;
            }

            Focus();
            _view.Select(ModelSelection.Variable(variableId, selection.kind == SelectionKind.Variable && selection.variableId == variableId ? selection.termId : 0));
            _pressed = variableId;
            _pressPosition = evt.position;
            _dragging = false;
            this.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (_pressed == 0 || _view.Session.IsReadOnly)
            {
                return;
            }

            if (!_dragging && Vector2.Distance(evt.position, _pressPosition) > DragThreshold)
            {
                _dragging = true;
                _slowClick?.Pause();
            }

            if (_dragging)
            {
                ShowDrop(DropIndex(evt.position));
            }
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (_pressed == 0)
            {
                return;
            }

            this.ReleasePointer(evt.pointerId);
            var id = _pressed;
            _pressed = 0;
            if (_dragging)
            {
                _dragging = false;
                _dropLine.style.display = DisplayStyle.None;
                var index = DropIndex(evt.position);
                var list = _view.Document.ListOf(id);
                var from = list.FindIndex(v => v.id == id);
                var to = index > from ? index - 1 : index;
                if (to != from && to >= 0)
                {
                    _view.Edit(list == _view.Document.inputs ? "Move Input" : "Move Output", d => ModelEdits.MoveVariable(d, id, to));
                }

                return;
            }

            if (_pressedSelected && !(_view.Session?.IsReadOnly ?? true))
            {
                // A slow second click on the selected row renames it, as in the Project window.
                _slowClick = schedule.Execute(() => BeginRename(id));
                _slowClick.ExecuteLater(SlowClickMs);
            }
        }

        /// <summary>The insertion index in the dragged variable's list for a pointer position.</summary>
        private int DropIndex(Vector2 position)
        {
            var list = _view.Document.ListOf(_pressed);
            if (list == null)
            {
                return -1;
            }

            for (var i = 0; i < list.Count; i++)
            {
                if (_variableRows.TryGetValue(list[i].id, out var row) && position.y < row.worldBound.center.y)
                {
                    return i;
                }
            }

            return list.Count;
        }

        private void ShowDrop(int index)
        {
            var list = _view.Document.ListOf(_pressed);
            if (list == null || index < 0)
            {
                _dropLine.style.display = DisplayStyle.None;
                return;
            }

            var anchor = index < list.Count ? _variableRows[list[index].id] : _variableRows[list[list.Count - 1].id];
            var top = index < list.Count ? anchor.layout.yMin : anchor.layout.yMax;
            _dropLine.style.position = Position.Absolute;
            _dropLine.style.left = 0;
            _dropLine.style.right = 0;
            _dropLine.style.top = top - 1f;
            _dropLine.style.display = DisplayStyle.Flex;
        }

        private void OnKeyDown(KeyDownEvent evt)
        {
            if (_renaming != 0 || Ui.IsTyping(this))
            {
                return;
            }

            var document = _view.Document;
            if (document == null)
            {
                return;
            }

            if (evt.keyCode == KeyCode.UpArrow || evt.keyCode == KeyCode.DownArrow)
            {
                var items = document.AllVariables().Select(v => ModelSelection.Variable(v.id)).Concat(new[] { ModelSelection.Rules(), ModelSelection.Settings }).ToList();
                var selection = _view.Selection;
                var current = items.FindIndex(s => s.kind == selection.kind && s.variableId == selection.variableId);
                var next = Mathf.Clamp(current + (evt.keyCode == KeyCode.UpArrow ? -1 : 1), 0, items.Count - 1);
                _view.Select(items[next]);
                evt.StopPropagation();
            }
        }
    }
}
