using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// Holds the working document of an editor window, so that Unity's Undo can record it and it survives domain reloads.
    /// It is never saved as an asset.
    /// </summary>
    internal sealed class ModelDocumentHolder : ScriptableObject
    {
        /// <summary>The working document.</summary>
        public ModelDocument document = new ModelDocument();

        /// <summary>Creates a holder that is not saved and not shown anywhere.</summary>
        public static ModelDocumentHolder Create(ModelDocument document)
        {
            var holder = CreateInstance<ModelDocumentHolder>();
            holder.hideFlags = HideFlags.DontSave | HideFlags.HideInHierarchy;
            holder.name = "Lotfi Model Editor document";
            holder.document = document;
            return holder;
        }
    }

    /// <summary>The persistent part of a session: what a window serializes to come back after a domain reload.</summary>
    [Serializable]
    internal sealed class SessionData
    {
        public string assetPath = string.Empty;
        public ModelDocumentHolder holder;
        public string savedKey = string.Empty;
        public string savedText = string.Empty;
        public string newLine = "\n";
        public List<string> losses = new List<string>();
        public bool lossesAcknowledged;
    }

    /// <summary>
    /// One open model: the file, its working document, the latest validation and the last valid system, saving and
    /// reverting. Every edit goes through <see cref="Edit"/>, which records it for Undo.
    /// </summary>
    internal sealed class ModelSession
    {
        private readonly SessionData _state;
        private ValidationResult _validation;
        private ValidationResult _lastValid;
        private int[] _lastValidInputIds = Array.Empty<int>();
        private string _key;
        private int _gesture = -1;

        private ModelSession(SessionData state)
        {
            _state = state;
        }

        /// <summary>Raised after the document changed (an edit, undo, redo, revert or reload).</summary>
        public event Action DocumentChanged;

        /// <summary>Raised after a validation.</summary>
        public event Action Validated;

        /// <summary>The project-relative path of the model file.</summary>
        public string AssetPath => _state.assetPath;

        /// <summary>The file name, e.g. <c>tipper.fll</c>.</summary>
        public string FileName => Path.GetFileName(_state.assetPath);

        /// <summary>Whether the file is MATLAB <c>.fis</c>, which the editor opens read-only.</summary>
        public bool IsReadOnly => IsFis(_state.assetPath);

        /// <summary>Why the file could not be opened (it does not parse), or <c>null</c>.</summary>
        public string LoadError { get; private set; }

        /// <summary>The 1-based line of <see cref="LoadError"/>, or 0.</summary>
        public int LoadErrorLine { get; private set; }

        /// <summary>The 1-based column of <see cref="LoadError"/> in its line, or 0 when the library does not give one.</summary>
        public int LoadErrorColumn { get; private set; }

        /// <summary>The text of the file as last read or written.</summary>
        public string FileText => _state.savedText;

        /// <summary>The working document.</summary>
        public ModelDocument Document => _state.holder != null ? _state.holder.document : null;

        /// <summary>The latest validation.</summary>
        public ValidationResult Validation
        {
            get
            {
                ValidateIfNeeded();
                return _validation;
            }
        }

        /// <summary>The last validation without problems (the model Try it shows), or <c>null</c> if there was none.</summary>
        public ValidationResult LastValid
        {
            get
            {
                _ = Validation;
                return _lastValid;
            }
        }

        /// <summary>The ids of the inputs of <see cref="LastValid"/>'s system, in its order.</summary>
        public IReadOnlyList<int> LastValidInputIds => _lastValidInputIds;

        /// <summary>Whether the document differs from the file.</summary>
        public bool IsDirty => Document != null && Key != _state.savedKey;

        /// <summary>What saving drops (comments and the like), until the first save.</summary>
        public IReadOnlyList<string> Losses
        {
            get
            {
                if (Document == null)
                {
                    return Array.Empty<string>();
                }

                var rules = ModelLosses.ScanRules(Document);
                return _state.lossesAcknowledged ? rules : _state.losses.Concat(rules).ToList();
            }
        }

        /// <summary>Asks the user to confirm that saving drops <see cref="Losses"/>; tests replace it.</summary>
        public Func<string, IReadOnlyList<string>, bool> ConfirmLosses { get; set; } = (file, losses) =>
            EditorUtility.DisplayDialog(
                "Save fuzzy model",
                $"Saving rewrites {file} as the library writes it, without:\n\n• {string.Join("\n• ", losses)}\n\nThe model itself is kept exactly.",
                "Save",
                "Cancel");

        private string Key => _key ?? (_key = Document?.ContentKey() ?? string.Empty);

        /// <summary>Whether the path names a model file the editor opens.</summary>
        public static bool IsModelPath(string path) =>
            !string.IsNullOrEmpty(path) && (path.EndsWith(".fll", StringComparison.OrdinalIgnoreCase) || IsFis(path));

        /// <summary>Opens a model file (a project-relative path).</summary>
        public static ModelSession Open(string assetPath)
        {
            var session = new ModelSession(new SessionData { assetPath = assetPath });
            session.Load(record: false);
            return session;
        }

        /// <summary>Continues a session after a domain reload.</summary>
        public static ModelSession Restore(SessionData state)
        {
            var session = new ModelSession(state);
            if (state.holder == null)
            {
                session.Load(record: false);
            }

            return session;
        }

        /// <summary>The state to serialize.</summary>
        public SessionData State => _state;

        /// <summary>Records the document for Undo, applies <paramref name="edit"/> and announces the change.</summary>
        public void Edit(string undoName, Action<ModelDocument> edit)
        {
            if (Document == null || IsReadOnly)
            {
                return;
            }

            Undo.RecordObject(_state.holder, undoName);
            edit(Document);
            OnDocumentChanged();
        }

        /// <summary>Starts a gesture (a drag) whose edits undo as one step.</summary>
        public void BeginGesture()
        {
            Undo.IncrementCurrentGroup();
            _gesture = Undo.GetCurrentGroup();
        }

        /// <summary>Ends the gesture started by <see cref="BeginGesture"/>.</summary>
        public void EndGesture()
        {
            if (_gesture >= 0)
            {
                Undo.CollapseUndoOperations(_gesture);
                _gesture = -1;
            }
        }

        /// <summary>Called after Unity restored the document (undo, redo).</summary>
        public void OnUndoRedo() => OnDocumentChanged();

        /// <summary>Validates now if the document changed since the last validation.</summary>
        public void ValidateIfNeeded()
        {
            if (_validation == null)
            {
                _validation = Validate();
                Validated?.Invoke();
            }
        }

        /// <summary>Writes the model to its file. Returns <c>false</c> when it has problems, is read-only, or the user cancels.</summary>
        public bool Save()
        {
            ValidateIfNeeded();
            if (Document == null || IsReadOnly || !_validation.IsValid)
            {
                return false;
            }

            if (!ConfirmIfLosing())
            {
                return false;
            }

            var text = _validation.Text;
            Write(_state.assetPath, text);
            Reload(text);
            return true;
        }

        /// <summary>Writes the model as a new <c>.fll</c> file (the way to keep changes of a read-only <c>.fis</c> model) and continues with that file.</summary>
        public bool SaveAs(string assetPath)
        {
            ValidateIfNeeded();
            if (Document == null || !_validation.IsValid || !assetPath.EndsWith(".fll", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!ConfirmIfLosing())
            {
                return false;
            }

            var text = _validation.Text;
            _state.assetPath = assetPath;
            Write(assetPath, text);
            Reload(text);
            return true;
        }

        /// <summary>Reloads the file, as an undoable step.</summary>
        public void Revert()
        {
            if (_state.holder == null)
            {
                Load(record: false);
                return;
            }

            Undo.RecordObject(_state.holder, "Revert Fuzzy Model");
            Load(record: true);
        }

        /// <summary>Whether the file on disk differs from what the session last read or wrote.</summary>
        public bool FileChangedOnDisk()
        {
            var full = FullPath(_state.assetPath);
            return File.Exists(full) && File.ReadAllText(full) != _state.savedText;
        }

        /// <summary>Follows the file to a new path after it was moved or renamed in the project.</summary>
        public void Moved(string newAssetPath) => _state.assetPath = newAssetPath;

        /// <summary>Destroys the document holder and its undo history.</summary>
        public void Close()
        {
            if (_state.holder != null)
            {
                Undo.ClearUndo(_state.holder);
                UnityEngine.Object.DestroyImmediate(_state.holder);
                _state.holder = null;
            }
        }

        /// <summary>The full path of a project-relative path (packages resolve to their folder).</summary>
        public static string FullPath(string assetPath) => Path.GetFullPath(assetPath);

        private static bool IsFis(string path) => path != null && path.EndsWith(".fis", StringComparison.OrdinalIgnoreCase);

        private bool ConfirmIfLosing()
        {
            var losses = Losses;
            if (losses.Count == 0 || ConfirmLosses(FileName, losses))
            {
                _state.lossesAcknowledged = true;
                return true;
            }

            return false;
        }

        private void Write(string assetPath, string text)
        {
            // Known before the import, whose postprocessing compares the file with it: our own save is not an outside change.
            _state.savedText = text;
            File.WriteAllText(FullPath(assetPath), text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }

        /// <summary>
        /// After saving: the document becomes what the file now says (rules in the library's canonical text), with the
        /// ids it had, so that selection and undo history still apply. The file has exactly the document's items.
        /// </summary>
        private void Reload(string text)
        {
            var reloaded = ModelReader.FromFll(text);
            AdoptIds(Document, reloaded, onlySameNames: false);
            _state.holder.document = reloaded;
            _state.savedText = text;
            _state.savedKey = reloaded.ContentKey();
            _state.losses = new List<string>();
            OnDocumentChanged();
        }

        /// <summary>
        /// Gives the items of a newly read document the ids of the items they replace (by position; with
        /// <paramref name="onlySameNames"/>, only where the names agree too) and fresh ids to the rest, so that no id of
        /// <paramref name="to"/> can collide with one that <paramref name="from"/> still uses.
        /// </summary>
        private static void AdoptIds(ModelDocument from, ModelDocument to, bool onlySameNames)
        {
            to.nextId = Math.Max(from.nextId, to.nextId);
            foreach (var variable in to.AllVariables())
            {
                variable.id = to.NewId();
                foreach (var term in variable.terms)
                {
                    term.id = to.NewId();
                }
            }

            foreach (var rule in to.rules)
            {
                rule.id = to.NewId();
            }

            void Variables(List<VariableDocument> source, List<VariableDocument> target)
            {
                for (var i = 0; i < Math.Min(source.Count, target.Count); i++)
                {
                    if (onlySameNames && source[i].name != target[i].name)
                    {
                        continue;
                    }

                    target[i].id = source[i].id;
                    for (var t = 0; t < Math.Min(source[i].terms.Count, target[i].terms.Count); t++)
                    {
                        if (!onlySameNames || source[i].terms[t].name == target[i].terms[t].name)
                        {
                            target[i].terms[t].id = source[i].terms[t].id;
                        }
                    }
                }
            }

            Variables(from.inputs, to.inputs);
            Variables(from.outputs, to.outputs);
            for (var r = 0; r < Math.Min(from.rules.Count, to.rules.Count); r++)
            {
                to.rules[r].id = from.rules[r].id;
            }
        }

        private void Load(bool record)
        {
            LoadError = null;
            LoadErrorLine = 0;
            LoadErrorColumn = 0;
            var full = FullPath(_state.assetPath);
            string text;
            try
            {
                text = File.ReadAllText(full);
            }
            catch (IOException exception)
            {
                LoadError = exception.Message;
                return;
            }
            catch (UnauthorizedAccessException exception)
            {
                LoadError = exception.Message;
                return;
            }

            _state.savedText = text;
            _state.newLine = text.Contains("\r\n") ? "\r\n" : "\n";
            ModelDocument document;
            List<string> losses;
            try
            {
                if (IsFis(_state.assetPath))
                {
                    var system = FuzzySystem.FromFis(text);
                    document = ModelReader.FromSystem(system);
                    losses = ModelLosses.ScanFis(text, system);
                }
                else
                {
                    document = ModelReader.FromFll(text);
                    losses = ModelLosses.ScanFll(text);
                }
            }
            catch (FuzzyFormatException exception)
            {
                LoadError = exception.Message;
                LoadErrorLine = exception.Line;
                LoadErrorColumn = ErrorColumn(text, exception);
                OnDocumentChanged();
                return;
            }

            if (_state.holder == null)
            {
                _state.holder = ModelDocumentHolder.Create(document);
            }
            else
            {
                if (!record)
                {
                    Undo.ClearUndo(_state.holder);
                }

                AdoptIds(_state.holder.document, document, onlySameNames: true);
                _state.holder.document = document;
            }

            _state.savedKey = document.ContentKey();
            _state.losses = losses;
            _state.lossesAcknowledged = false;
            OnDocumentChanged();
        }

        /// <summary>The column in the file of a rule error: where the rule starts on its line plus the parser's column.</summary>
        private static int ErrorColumn(string text, FuzzyFormatException exception)
        {
            if (exception.Line <= 0 || !(exception.InnerException is RuleSyntaxException syntax) || syntax.Column <= 0)
            {
                return 0;
            }

            var lines = text.Replace("\r\n", "\n").Split('\n');
            if (exception.Line > lines.Length)
            {
                return 0;
            }

            var line = lines[exception.Line - 1];
            var colon = line.IndexOf(':');
            if (colon < 0)
            {
                return 0;
            }

            var start = colon + 1;
            while (start < line.Length && char.IsWhiteSpace(line[start]))
            {
                start++;
            }

            return start + syntax.Column;
        }

        private void OnDocumentChanged()
        {
            _key = null;
            _validation = null;
            DocumentChanged?.Invoke();
        }

        private ValidationResult Validate()
        {
            if (Document == null)
            {
                return new ValidationResult(Array.Empty<Problem>(), null, null, Array.Empty<int>());
            }

            var result = ModelValidator.Validate(Document, _state.newLine);
            if (result.IsValid)
            {
                _lastValid = result;
                _lastValidInputIds = Document.inputs.Select(v => v.id).ToArray();
            }

            return result;
        }
    }
}
