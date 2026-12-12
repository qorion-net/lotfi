using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>What the outline has selected.</summary>
    internal enum SelectionKind
    {
        None,
        Variable,
        Rules,
        Settings,
    }

    /// <summary>The selection of an editor window: an outline item and, on a variable's page, a term; on the Rules page, a rule.</summary>
    [Serializable]
    internal struct ModelSelection : IEquatable<ModelSelection>
    {
        public SelectionKind kind;
        public int variableId;
        public int termId;
        public int ruleId;

        public static ModelSelection Variable(int id, int termId = 0) => new ModelSelection { kind = SelectionKind.Variable, variableId = id, termId = termId };

        public static ModelSelection Rules(int ruleId = 0) => new ModelSelection { kind = SelectionKind.Rules, ruleId = ruleId };

        public static ModelSelection Settings => new ModelSelection { kind = SelectionKind.Settings };

        public bool Equals(ModelSelection other) => kind == other.kind && variableId == other.variableId && termId == other.termId && ruleId == other.ruleId;

        public override bool Equals(object obj) => obj is ModelSelection other && Equals(other);

        public override int GetHashCode() => ((((int)kind * 397) ^ variableId) * 397 ^ termId) * 397 ^ ruleId;
    }

    /// <summary>What the view needs from the window that hosts it (and what tests replace).</summary>
    internal interface IModelEditorHost
    {
        /// <summary>The selection, kept by the window across domain reloads.</summary>
        ModelSelection Selection { get; set; }

        /// <summary>Saves the model; <c>false</c> when it could not be saved.</summary>
        bool Save();

        /// <summary>Reloads the model from its file.</summary>
        void Revert();

        /// <summary>Asks for a <c>.fll</c> path and saves the model there.</summary>
        void SaveAsFll();

        /// <summary>Opens the file in the external text editor, at a line when it is above 0.</summary>
        void OpenExternally(int line);

        /// <summary>Selects the file in the Project window.</summary>
        void ShowInProject();

        /// <summary>Called when the document changed, to update the title and the unsaved-changes state.</summary>
        void DocumentStateChanged();

        /// <summary>Opens another model file.</summary>
        void OpenModel(string assetPath);

        /// <summary>Starts creating a new model file in the Project window.</summary>
        void CreateModel();
    }

    /// <summary>
    /// The model editor: a toolbar (file, Save, Revert, status), an outline (inputs, outputs, Rules, Settings), the page
    /// of the selected item, and Try it, which evaluates the last valid model. It reads the document of a
    /// <see cref="ModelSession"/> and makes every change through it.
    /// </summary>
    internal sealed class ModelEditorView : VisualElement
    {
        private const long ValidationDelayMs = 120;

        private readonly IModelEditorHost _host;
        private readonly Dictionary<int, double> _tryValues = new Dictionary<int, double>();
        private ModelSession _session;
        private Toolbar _toolbar;
        private Label _title;
        private Label _kind;
        private ToolbarButton _save;
        private ToolbarButton _revert;
        private ToolbarMenu _status;
        private VisualElement _statusIcon;
        private VisualElement _banners;
        private VisualElement _columns;
        private OutlinePane _outline;
        private VisualElement _detail;
        private VariablePage _variablePage;
        private RulesPage _rulesPage;
        private SettingsPage _settingsPage;
        private VisualElement _emptyDetail;
        private TryItPane _tryIt;
        private VisualElement _special;
        private IVisualElementScheduledItem _validation;
        private Target? _pendingFocus;

        public ModelEditorView(IModelEditorHost host)
        {
            _host = host;
            AddToClassList("lotfi-model-editor");
            AddToClassList(EditorGUIUtility.isProSkin ? "lotfi--dark" : "lotfi--light");
            var sheet = Ui.StyleSheet;
            if (sheet != null)
            {
                styleSheets.Add(sheet);
            }

            focusable = true;
            RegisterCallback<KeyDownEvent>(OnKeyDown);
            Build();
        }

        /// <summary>The open model, or <c>null</c>.</summary>
        public ModelSession Session => _session;

        /// <summary>The working document, or <c>null</c>.</summary>
        public ModelDocument Document => _session?.Document;

        /// <summary>The latest problems, from the last validation that finished.</summary>
        public ValidationResult Problems { get; private set; }

        /// <summary>How often the view has refreshed itself from the session (for tests of what triggers work).</summary>
        public int RefreshCount { get; private set; }

        /// <summary>How often the view has evaluated the model for Try it and the rule activations (for tests).</summary>
        public int EvaluationCount { get; private set; }

        /// <summary>The selection.</summary>
        public ModelSelection Selection => _host.Selection;

        /// <summary>The outline, for tests.</summary>
        public OutlinePane Outline => _outline;

        /// <summary>The page of a variable, for tests.</summary>
        public VariablePage VariablePage => _variablePage;

        /// <summary>The Rules page, for tests.</summary>
        public RulesPage RulesPage => _rulesPage;

        /// <summary>The Settings page, for tests.</summary>
        public SettingsPage SettingsPage => _settingsPage;

        /// <summary>Try it, for tests.</summary>
        public TryItPane TryIt => _tryIt;

        /// <summary>The Save button, for tests.</summary>
        public Button SaveButton => _save;

        /// <summary>The status menu, for tests.</summary>
        public ToolbarMenu Status => _status;

        /// <summary>Shows a session (or none).</summary>
        public void SetSession(ModelSession session)
        {
            if (_session != null)
            {
                _session.DocumentChanged -= OnDocumentChanged;
                _session.Validated -= OnValidated;
            }

            _session = session;
            Problems = null;
            _tryValues.Clear();
            if (_session != null)
            {
                _session.DocumentChanged += OnDocumentChanged;
                _session.Validated += OnValidated;
            }

            Refresh();
            ValidateNow();
        }

        /// <summary>Validates now instead of after the short delay that follows an edit.</summary>
        public void ValidateNow()
        {
            _validation?.Pause();
            _validation = null;
            _session?.ValidateIfNeeded();
        }

        /// <summary>Records and applies an edit.</summary>
        public void Edit(string undoName, Action<ModelDocument> edit) => _session?.Edit(undoName, edit);

        /// <summary>Selects an outline item (and a term or rule), showing its page.</summary>
        public void Select(ModelSelection selection)
        {
            if (selection.Equals(_host.Selection))
            {
                return;
            }

            _host.Selection = selection;
            Refresh();
        }

        /// <summary>Selects the item of a problem and puts the focus on its field.</summary>
        public void Navigate(Target target)
        {
            switch (target.Kind)
            {
                case TargetKind.Variable:
                    Select(ModelSelection.Variable(target.Id));
                    break;
                case TargetKind.Term:
                    Select(ModelSelection.Variable(target.Id, target.TermId));
                    break;
                case TargetKind.Rule:
                    Select(ModelSelection.Rules(target.Id));
                    break;
                case TargetKind.Rules:
                    Select(ModelSelection.Rules());
                    break;
                case TargetKind.Settings:
                case TargetKind.Model:
                    Select(ModelSelection.Settings);
                    break;
                case TargetKind.Inputs:
                case TargetKind.Outputs:
                    Select(default);
                    break;
            }

            RequestFocus(target);
        }

        /// <summary>Asks the page of <paramref name="target"/> to focus its field once it is laid out.</summary>
        public void RequestFocus(Target target)
        {
            _pendingFocus = target;
            schedule.Execute(() =>
            {
                if (_pendingFocus.HasValue)
                {
                    var pending = _pendingFocus.Value;
                    _pendingFocus = null;
                    (CurrentPage as IFocusTarget)?.Focus(pending);
                }
            });
        }

        /// <summary>The Try it value of an input (the middle of its range until set).</summary>
        public double TryValue(VariableDocument input)
        {
            if (_tryValues.TryGetValue(input.id, out var value))
            {
                return value;
            }

            var (min, max) = ModelEdits.UsableRange(input);
            return 0.5 * (min + max);
        }

        /// <summary>Sets a Try it value and evaluates again.</summary>
        public void SetTryValue(int inputId, double value)
        {
            _tryValues[inputId] = value;
            _tryIt.Refresh(this);
            _rulesPage.RefreshActivations(this);
        }

        /// <summary>Evaluates the last valid model at the Try it values; <c>null</c> when there is no valid model.</summary>
        public Explanation Explain()
        {
            var valid = _session?.LastValid;
            var document = Document;
            if (valid?.System == null || document == null)
            {
                return null;
            }

            EvaluationCount++;
            var system = valid.System;
            var ids = _session.LastValidInputIds;
            var values = new double[system.Inputs.Count];
            for (var i = 0; i < values.Length; i++)
            {
                var input = i < ids.Count ? document.FindVariable(ids[i]) : null;
                values[i] = input != null && _tryValues.TryGetValue(input.id, out var value)
                    ? value
                    : 0.5 * (system.Inputs[i].Min + system.Inputs[i].Max);
                values[i] = Math.Min(Math.Max(values[i], system.Inputs[i].Min), system.Inputs[i].Max);
            }

            return system.Explain(values);
        }

        /// <summary>Rebuilds or updates every part from the session.</summary>
        public void Refresh()
        {
            RefreshCount++;
            var document = Document;
            var error = _session?.LoadError != null;
            _special.Clear();
            _special.style.display = DisplayStyle.None;
            _columns.style.display = DisplayStyle.Flex;
            if (_session == null)
            {
                ShowSpecial(StartPage());
            }
            else if (error)
            {
                ShowSpecial(new ErrorPage(_session, _host));
            }

            RefreshToolbar();
            RefreshBanners();
            if (document == null || error)
            {
                return;
            }

            var selection = Validate(_host.Selection, document);
            if (!selection.Equals(_host.Selection))
            {
                _host.Selection = selection;
            }

            _outline.Refresh(this);
            var page = CurrentPage;
            foreach (var candidate in new VisualElement[] { _variablePage, _rulesPage, _settingsPage, _emptyDetail })
            {
                candidate.style.display = candidate == page ? DisplayStyle.Flex : DisplayStyle.None;
            }

            switch (selection.kind)
            {
                case SelectionKind.Variable:
                    _variablePage.Refresh(this);
                    break;
                case SelectionKind.Rules:
                    _rulesPage.Refresh(this);
                    break;
                case SelectionKind.Settings:
                    _settingsPage.Refresh(this);
                    break;
            }

            _tryIt.Refresh(this);
            _host.DocumentStateChanged();
        }

        private VisualElement CurrentPage => _host.Selection.kind switch
        {
            SelectionKind.Variable => _variablePage,
            SelectionKind.Rules => _rulesPage,
            SelectionKind.Settings => _settingsPage,
            _ => _emptyDetail,
        };

        /// <summary>A selection that still exists: a removed variable or term falls back to its parent.</summary>
        private static ModelSelection Validate(ModelSelection selection, ModelDocument document)
        {
            switch (selection.kind)
            {
                case SelectionKind.Variable:
                    var variable = document.FindVariable(selection.variableId);
                    if (variable == null)
                    {
                        var first = document.inputs.FirstOrDefault() ?? document.outputs.FirstOrDefault();
                        return first != null ? ModelSelection.Variable(first.id) : ModelSelection.Rules();
                    }

                    return variable.FindTerm(selection.termId) == null ? ModelSelection.Variable(variable.id) : selection;
                case SelectionKind.Rules:
                    return document.FindRule(selection.ruleId) == null ? ModelSelection.Rules() : selection;
                case SelectionKind.None:
                    var any = document.inputs.FirstOrDefault() ?? document.outputs.FirstOrDefault();
                    return any != null ? ModelSelection.Variable(any.id) : ModelSelection.Rules();
                default:
                    return selection;
            }
        }

        private void Build()
        {
            _toolbar = new Toolbar().WithClass("lotfi-toolbar");
            _title = new Label().WithClass("lotfi-toolbar__title");
            _kind = new Label().WithClass("lotfi-toolbar__kind");
            _save = new ToolbarButton(() => _host.Save()) { text = "Save", tooltip = "Save the model to its file (Ctrl+S)" };
            _revert = new ToolbarButton(() => _host.Revert()) { text = "Revert", tooltip = "Discard the changes and reload the file" };
            _status = new ToolbarMenu().WithClass("lotfi-toolbar__status");
            _statusIcon = new VisualElement().WithClass("lotfi-status-icon");
            _status.Insert(0, _statusIcon);
            var more = new ToolbarMenu { text = "File" };
            more.menu.AppendAction("Open as Text", _ => _host.OpenExternally(0), _ => _session != null ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            more.menu.AppendAction("Show in Project", _ => _host.ShowInProject(), _ => _session != null ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            more.menu.AppendAction("Save as .fll…", _ => _host.SaveAsFll(), _ => _session?.LoadError == null && _session?.Document != null ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
            _toolbar.Add(_title);
            _toolbar.Add(_kind);
            _toolbar.Add(_save);
            _toolbar.Add(_revert);
            _toolbar.Add(new ToolbarSpacer { style = { flexGrow = 1 } });
            _toolbar.Add(_status);
            _toolbar.Add(more);
            Add(_toolbar);

            _banners = new VisualElement();
            Add(_banners);

            _special = new VisualElement { style = { flexGrow = 1 } };
            Add(_special);

            _columns = new VisualElement().WithClass("lotfi-columns");
            _outline = new OutlinePane(this);
            _detail = Ui.VerticalScroll().WithClass("lotfi-detail");
            _variablePage = new VariablePage(this);
            _rulesPage = new RulesPage(this);
            _settingsPage = new SettingsPage(this);
            _emptyDetail = new Label("Add an input or an output to start.").WithClass("lotfi-page", "lotfi-empty");
            _detail.Add(_variablePage);
            _detail.Add(_rulesPage);
            _detail.Add(_settingsPage);
            _detail.Add(_emptyDetail);
            _tryIt = new TryItPane(this);
            _columns.Add(_outline);
            _columns.Add(new Splitter(_outline, columnIsLeft: true, minimum: 140f));
            _columns.Add(_detail);
            _columns.Add(new Splitter(_tryIt, columnIsLeft: false, minimum: 260f));
            _columns.Add(_tryIt);
            Add(_columns);
        }

        private void ShowSpecial(VisualElement content)
        {
            _special.Add(content);
            _special.style.display = DisplayStyle.Flex;
            _columns.style.display = DisplayStyle.None;
        }

        private VisualElement StartPage()
        {
            var page = new VisualElement().WithClass("lotfi-start-page");
            page.Add(new Label("No fuzzy model is open.").WithClass("lotfi-page__title"));
            page.Add(new Label("Double-click a .fll file in the Project window, pick one here, or create one with Assets › Create › Lotfi › Fuzzy Model.").WithClass("lotfi-empty"));
            var picker = new ObjectField("Model") { objectType = typeof(FuzzySystemAsset), allowSceneObjects = false };
            picker.RegisterValueChangedCallback(evt =>
            {
                var path = evt.newValue == null ? null : AssetDatabase.GetAssetPath(evt.newValue);
                if (ModelSession.IsModelPath(path))
                {
                    _host.OpenModel(path);
                }
            });
            page.Add(picker);
            page.Add(new Button(_host.CreateModel) { text = "New Model…" });
            return page;
        }

        private void RefreshToolbar()
        {
            var session = _session;
            _title.text = session == null ? "Lotfi Model Editor" : session.FileName;
            var valid = session?.LastValid?.System;
            _kind.text = session?.LoadError == null && valid != null ? valid.Kind.ToString() : string.Empty;
            var editable = session != null && !session.IsReadOnly && session.LoadError == null;
            _save.style.display = editable ? DisplayStyle.Flex : DisplayStyle.None;
            _revert.style.display = editable ? DisplayStyle.Flex : DisplayStyle.None;
            _save.SetEnabled(session != null && session.LoadError == null && session.IsDirty && (Problems?.IsValid ?? false));
            _revert.SetEnabled(session != null && session.LoadError == null && session.IsDirty);
            _status.menu.MenuItems().Clear();
            if (session == null || session.LoadError != null || Problems == null)
            {
                _status.text = session?.LoadError != null ? "Does not parse" : string.Empty;
                _statusIcon.style.backgroundImage = session?.LoadError != null ? Ui.ErrorIcon : null;
                _status.SetEnabled(false);
                return;
            }

            _status.SetEnabled(true);
            var problems = Problems.Problems;
            if (problems.Count == 0)
            {
                _status.text = "Valid";
                _statusIcon.style.backgroundImage = Ui.Icon("GreenCheckmark") ?? Ui.Icon("TestPassed");
                _status.menu.AppendAction("The model has no problems.", _ => { }, DropdownMenuAction.Status.Disabled);
                return;
            }

            _status.text = problems.Count == 1 ? "1 problem" : $"{problems.Count} problems";
            _statusIcon.style.backgroundImage = Ui.ErrorIcon;
            foreach (var problem in problems)
            {
                var place = Describe(problem.Target);
                // Menu paths split at '/', so the text cannot contain one.
                var text = (place.Length > 0 ? place + ": " : string.Empty) + problem.Summary;
                _status.menu.AppendAction(text.Replace('/', '\u2215'), _ => Navigate(problem.Target));
            }
        }

        /// <summary>Where a problem is, in words: the variable, term or rule.</summary>
        public string Describe(Target target)
        {
            var document = Document;
            switch (target.Kind)
            {
                case TargetKind.Variable:
                    return document?.FindVariable(target.Id)?.name ?? string.Empty;
                case TargetKind.Term:
                    var variable = document?.FindVariable(target.Id);
                    var term = variable?.FindTerm(target.TermId);
                    return variable == null || term == null ? string.Empty : $"{variable.name} › {term.name}";
                case TargetKind.Rule:
                    // The parser's message names the rule itself.
                    return string.Empty;
                case TargetKind.Settings:
                    return "Settings";
                case TargetKind.Inputs:
                    return "Inputs";
                case TargetKind.Outputs:
                    return "Outputs";
                default:
                    return string.Empty;
            }
        }

        private void RefreshBanners()
        {
            _banners.Clear();
            if (_session == null || _session.LoadError != null || _session.Document == null)
            {
                return;
            }

            if (_session.IsReadOnly)
            {
                _banners.Add(new HelpBox($"{_session.FileName} is a MATLAB model and opens read-only. Try it works; File › Save as .fll… writes an editable copy.", HelpBoxMessageType.Info).WithClass("lotfi-banner"));
            }

            var losses = _session.Losses;
            if (losses.Count > 0)
            {
                var verb = _session.IsReadOnly ? "Saving as .fll writes the model" : "Saving rewrites the file";
                _banners.Add(new HelpBox($"{verb} as the library writes it, without: {string.Join("; ", losses)}.", HelpBoxMessageType.Warning).WithClass("lotfi-banner"));
            }
        }

        private void OnDocumentChanged()
        {
            Refresh();

            // Validation follows the edits within the delay, also while a handle is being dragged: a pending run is not
            // postponed by further edits.
            if (_validation == null)
            {
                _validation = schedule.Execute(() =>
                {
                    _validation = null;
                    _session?.ValidateIfNeeded();
                });
                _validation.ExecuteLater(ValidationDelayMs);
            }
        }

        private void OnValidated()
        {
            Problems = _session?.Validation;
            Refresh();
        }

        private void OnKeyDown(KeyDownEvent evt)
        {
            if (_session == null || _session.Document == null || Ui.IsTyping(this))
            {
                return;
            }

            if (evt.keyCode == KeyCode.Delete || (evt.keyCode == KeyCode.Backspace && evt.commandKey))
            {
                if (DeleteSelection())
                {
                    evt.StopPropagation();
                }
            }
            else if (evt.keyCode == KeyCode.F2)
            {
                RenameSelection();
                evt.StopPropagation();
            }
        }

        /// <summary>Removes the selected term, rule or variable: a term or rule on its page, otherwise the variable.</summary>
        public bool DeleteSelection()
        {
            var selection = _host.Selection;
            var document = Document;
            if (document == null || _session.IsReadOnly)
            {
                return false;
            }

            if (_outline.HasFocusWithin() || (selection.kind == SelectionKind.Variable && selection.termId == 0))
            {
                if (selection.kind != SelectionKind.Variable || document.FindVariable(selection.variableId) == null)
                {
                    return false;
                }

                var id = selection.variableId;
                Edit("Remove Variable", d => ModelEdits.RemoveVariable(d, id));
                return true;
            }

            if (selection.kind == SelectionKind.Variable && selection.termId != 0)
            {
                var term = selection.termId;
                Edit("Remove Term", d => ModelEdits.RemoveTerm(d, term));
                return true;
            }

            if (selection.kind == SelectionKind.Rules && selection.ruleId != 0)
            {
                var rule = selection.ruleId;
                var index = document.rules.FindIndex(r => r.id == rule);
                Edit("Remove Rule", d => ModelEdits.RemoveRule(d, rule));
                var next = index < Document.rules.Count ? Document.rules[index] : Document.rules.LastOrDefault();
                Select(ModelSelection.Rules(next?.id ?? 0));
                return true;
            }

            return false;
        }

        /// <summary>Starts renaming the selection: inline in the outline, or the name field of the selected term.</summary>
        public void RenameSelection()
        {
            var selection = _host.Selection;
            if (_session.IsReadOnly)
            {
                return;
            }

            if (selection.kind == SelectionKind.Variable && selection.termId != 0 && !_outline.HasFocusWithin())
            {
                RequestFocus(Target.Term(selection.variableId, selection.termId, Field.Name));
            }
            else if (selection.kind == SelectionKind.Variable)
            {
                _outline.BeginRename(selection.variableId);
            }
            else if (selection.kind == SelectionKind.Rules && selection.ruleId != 0)
            {
                RequestFocus(Target.Rule(selection.ruleId));
            }
        }
    }

    /// <summary>A page that can put the keyboard focus on the field of a target.</summary>
    internal interface IFocusTarget
    {
        void Focus(Target target);
    }
}
