using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.ProjectWindowCallback;
using UnityEditor.ShortcutManagement;
using UnityEditorInternal;
using UnityEngine;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// The Lotfi Model Editor window (<c>Window › Lotfi › Model Editor</c>), which opens when a <c>.fll</c> or
    /// <c>.fis</c> file is double-clicked. Unsaved changes are marked and offered for saving when the window closes;
    /// Ctrl+S saves, Delete removes the selected item, F2 renames it, and Undo and Redo use the editor's history.
    /// </summary>
    internal sealed class ModelEditorWindow : EditorWindow, IModelEditorHost
    {
        [SerializeField]
        private SessionData state;

        [SerializeField]
        private ModelSelection selection;

        private ModelSession _session;
        private ModelEditorView _view;

        /// <summary>The open file, or an empty string.</summary>
        public string AssetPath => _session?.AssetPath ?? string.Empty;

        /// <summary>The open session, for tests and the capture tool.</summary>
        public ModelSession Session => _session;

        /// <summary>The view, for tests and the capture tool.</summary>
        public ModelEditorView View => _view;

        /// <inheritdoc />
        public ModelSelection Selection
        {
            get => selection;
            set => selection = value;
        }

        /// <summary>Opens the window (with the model it last showed).</summary>
        [MenuItem("Window/Lotfi/Model Editor", priority = 2100)]
        public static void ShowWindow()
        {
            var window = GetWindow<ModelEditorWindow>();
            window.titleContent = new GUIContent("Lotfi Model Editor");
            window.Show();
        }

        /// <summary>Opens a model file: in the window that already shows it, in a window without unsaved changes, or in a new one.</summary>
        public static ModelEditorWindow Open(string assetPath)
        {
            var windows = Resources.FindObjectsOfTypeAll<ModelEditorWindow>();
            var window = windows.FirstOrDefault(w => string.Equals(w.AssetPath, assetPath, StringComparison.Ordinal))
                ?? windows.FirstOrDefault(w => !w.hasUnsavedChanges)
                ?? CreateWindow<ModelEditorWindow>(typeof(ModelEditorWindow));
            if (window.AssetPath != assetPath)
            {
                window.Load(assetPath);
            }

            window.Show();
            window.Focus();
            return window;
        }

        /// <summary>Creates a model file with the minimal model (named after the file) and imports it.</summary>
        public static void CreateModelFile(string assetPath)
        {
            var name = Path.GetFileNameWithoutExtension(assetPath);
            File.WriteAllText(ModelSession.FullPath(assetPath), ModelEdits.NewModelText(name), new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        }

        /// <inheritdoc />
        public override void SaveChanges()
        {
            if (Save())
            {
                base.SaveChanges();
            }
        }

        /// <inheritdoc />
        public bool Save()
        {
            if (_session == null)
            {
                return false;
            }

            // A field being typed in commits when it loses the focus; save what the user sees.
            var focused = rootVisualElement.panel?.focusController?.focusedElement;
            focused?.Blur();
            _view?.ValidateNow();
            if (_session.Validation != null && !_session.Validation.IsValid)
            {
                ShowNotification(new GUIContent("The model has problems and cannot be saved."));
                return false;
            }

            if (_session.IsReadOnly)
            {
                SaveAsFll();
                return false;
            }

            var saved = _session.Save();
            UpdateTitle();
            return saved;
        }

        /// <inheritdoc />
        public void Revert()
        {
            if (_session == null)
            {
                return;
            }

            if (_session.IsDirty && !EditorUtility.DisplayDialog("Revert fuzzy model", $"Discard the changes to {_session.FileName} and reload it? Undo can bring them back.", "Revert", "Cancel"))
            {
                return;
            }

            _session.Revert();
            _view?.ValidateNow();
        }

        /// <inheritdoc />
        public void SaveAsFll()
        {
            if (_session?.Document == null)
            {
                return;
            }

            var folder = Path.GetDirectoryName(_session.AssetPath)?.Replace('\\', '/') ?? "Assets";
            var path = EditorUtility.SaveFilePanelInProject("Save as .fll", Path.GetFileNameWithoutExtension(_session.AssetPath), "fll", "Save the model as a FuzzyLite file.", folder);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            _view?.ValidateNow();
            if (!_session.SaveAs(path))
            {
                ShowNotification(new GUIContent("The model has problems and cannot be saved."));
                return;
            }

            _view.SetSession(_session);
            UpdateTitle();
        }

        /// <inheritdoc />
        public void OpenExternally(int line)
        {
            if (_session != null)
            {
                InternalEditorUtility.OpenFileAtLineExternal(ModelSession.FullPath(_session.AssetPath), Math.Max(line, 1));
            }
        }

        /// <inheritdoc />
        public void ShowInProject()
        {
            var asset = _session == null ? null : AssetDatabase.LoadMainAssetAtPath(_session.AssetPath);
            if (asset != null)
            {
                EditorGUIUtility.PingObject(asset);
                UnityEditor.Selection.activeObject = asset;
            }
        }

        /// <inheritdoc />
        public void DocumentStateChanged() => UpdateTitle();

        /// <inheritdoc />
        public void OpenModel(string assetPath) => Load(assetPath);

        /// <inheritdoc />
        public void CreateModel() => StartCreatingModel();

        /// <summary>Shows a model file in this window.</summary>
        public void Load(string assetPath)
        {
            _session?.Close();
            _session = ModelSession.Open(assetPath);
            state = _session.State;
            selection = default;
            _view?.SetSession(_session);
            UpdateTitle();
        }

#if UNITY_6000_3_OR_NEWER
        // Unity 6.3 identifies objects by EntityId; its instance-id overloads are obsolete.
        [OnOpenAsset(0)]
        private static bool OnOpenAsset(EntityId entityId, int line) => OpenModelAsset(AssetDatabase.GetAssetPath(entityId));
#else
        [OnOpenAsset(0)]
        private static bool OnOpenAsset(int instanceId, int line) => OpenModelAsset(AssetDatabase.GetAssetPath(instanceId));
#endif

        /// <summary>Opens a double-clicked <c>.fll</c> or <c>.fis</c> model; other assets are left to other handlers.</summary>
        private static bool OpenModelAsset(string path)
        {
            if (!ModelSession.IsModelPath(path) || !(AssetDatabase.LoadMainAssetAtPath(path) is FuzzySystemAsset))
            {
                return false;
            }

            Open(path);
            return true;
        }

        [MenuItem("Assets/Create/Lotfi/Fuzzy Model", priority = 401)]
        private static void StartCreatingModel()
        {
            var folder = "Assets";
            var selected = UnityEditor.Selection.activeObject == null ? null : AssetDatabase.GetAssetPath(UnityEditor.Selection.activeObject);
            if (!string.IsNullOrEmpty(selected))
            {
                folder = AssetDatabase.IsValidFolder(selected) ? selected : Path.GetDirectoryName(selected)?.Replace('\\', '/') ?? folder;
            }

            var path = AssetDatabase.GenerateUniqueAssetPath(folder + "/FuzzyModel.fll");
            ProjectWindowUtil.StartNameEditingIfProjectWindowExists(0, CreateInstance<CreateModelAction>(), path, EditorGUIUtility.FindTexture("TextAsset Icon"), null);
        }

        [Shortcut("Lotfi/Model Editor/Save", typeof(ModelEditorWindow), KeyCode.S, ShortcutModifiers.Action)]
        private static void SaveShortcut(ShortcutArguments arguments) => (arguments.context as ModelEditorWindow)?.Save();

        [InitializeOnLoadMethod]
        private static void Register() => ModelEditorLink.Open = path => Open(path);

        private void OnEnable()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
            if (state != null && (state.holder != null || !string.IsNullOrEmpty(state.assetPath)))
            {
                _session = ModelSession.Restore(state);
                state = _session.State;
            }
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
        }

        private void OnDestroy()
        {
            _session?.Close();
            _session = null;
        }

        private void CreateGUI()
        {
            _view = new ModelEditorView(this);
            rootVisualElement.Add(_view);
            _view.SetSession(_session);
            UpdateTitle();
        }

        private void OnUndoRedo()
        {
            _session?.OnUndoRedo();
        }

        private void UpdateTitle()
        {
            var title = _session == null ? "Lotfi Model Editor" : _session.FileName;
            titleContent = new GUIContent(title, EditorGUIUtility.FindTexture("TextAsset Icon"));
            hasUnsavedChanges = _session != null && _session.IsDirty;
            saveChangesMessage = _session == null ? string.Empty : $"{_session.FileName} has unsaved changes. Save them?";
        }

        /// <summary>Follows the open file when the project changes: a reimport reloads it unless there are unsaved changes; a move follows it.</summary>
        private sealed class Watcher : AssetPostprocessor
        {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
            {
                foreach (var window in Resources.FindObjectsOfTypeAll<ModelEditorWindow>())
                {
                    var session = window._session;
                    if (session == null)
                    {
                        continue;
                    }

                    var index = Array.IndexOf(movedFrom, session.AssetPath);
                    if (index >= 0)
                    {
                        session.Moved(moved[index]);
                        window.UpdateTitle();
                        window._view?.Refresh();
                        continue;
                    }

                    if (imported.Contains(session.AssetPath) && session.FileChangedOnDisk())
                    {
                        if (session.IsDirty)
                        {
                            window.ShowNotification(new GUIContent($"{session.FileName} changed on disk. Revert to load it."));
                        }
                        else
                        {
                            session.Revert();
                            window._view?.ValidateNow();
                        }
                    }
                }
            }
        }

        /// <summary>Writes the new model once the user has named the file in the Project window.</summary>
        private sealed class CreateModelAction : EndNameEditAction
        {
            public override void Action(int instanceId, string pathName, string resourceFile)
            {
                if (!pathName.EndsWith(".fll", StringComparison.OrdinalIgnoreCase))
                {
                    pathName += ".fll";
                }

                CreateModelFile(pathName);
                var asset = AssetDatabase.LoadMainAssetAtPath(pathName);
                ProjectWindowUtil.ShowCreatedAsset(asset);
                Open(pathName);
            }
        }
    }
}
