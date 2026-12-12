using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Lotfi.Unity.Editor
{
    /// <summary>
    /// The inspector of a <see cref="FuzzySystemAsset"/>: compile errors with their line, the membership functions of
    /// every variable, the rules, and a live "try it" view (sliders for the inputs → rule activations, aggregated output
    /// sets and crisp values).
    /// </summary>
    [CustomEditor(typeof(FuzzySystemAsset))]
    internal sealed class FuzzySystemAssetEditor : UnityEditor.Editor
    {
        private readonly FuzzySystemView _view = new FuzzySystemView();
        private SerializedProperty _format;
        private SerializedProperty _integrationMode;
        private SerializedProperty _source;
        private FuzzySystem _system;
        private double[] _values = Array.Empty<double>();
        private Explanation _explanation;

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            var asset = (FuzzySystemAsset)target;
            var path = AssetDatabase.GetAssetPath(asset);
            var imported = path.Length > 0 && AssetImporter.GetAtPath(path) is FuzzyModelImporter;
            if (imported)
            {
                var open = ModelEditorLink.Open;
                var how = open == null ? "Edit that file" : "Open it in the Lotfi Editor or edit the file";
                EditorGUILayout.HelpBox($"Imported from {Path.GetFileName(path)}. {how} to change the model; choose the integration in the import settings.", MessageType.None);
                if (open != null)
                {
                    // The inspector of an imported asset is disabled; the button changes nothing here, so keep it usable.
                    using (new ForceEnabledScope(true))
                    {
                        if (GUILayout.Button("Open in Lotfi Editor"))
                        {
                            open(path);
                            GUIUtility.ExitGUI();
                        }
                    }
                }
            }
            else
            {
                serializedObject.Update();
                EditorGUILayout.PropertyField(_format);
                EditorGUILayout.PropertyField(_integrationMode);
                EditorGUILayout.PropertyField(_source);
                if (serializedObject.ApplyModifiedProperties())
                {
                    asset.SetSource(asset.Source, asset.Format, asset.IntegrationMode);
                }
            }

            if (!asset.TryGetSystem(out var system))
            {
                DrawError(asset);
                return;
            }

            if (!ReferenceEquals(system, _system))
            {
                _system = system;
                _values = FuzzySystemView.Midpoints(system);
                _explanation = null;
            }

            EditorGUILayout.Space();
            FuzzySystemView.DrawSummary(system);
            EditorGUILayout.Space();

            // An imported asset is shown read-only; the "try it" controls change nothing on disk, so keep them usable.
            using (new ForceEnabledScope(true))
            {
                EditorGUILayout.LabelField("Try it", EditorStyles.boldLabel);
                if (_explanation == null)
                {
                    _explanation = system.Explain(_values);
                }

                if (_view.DrawInputs(system, _values, _explanation))
                {
                    _explanation = system.Explain(_values);
                    Repaint();
                }

                if (GUILayout.Button("Reset inputs to the middle of their ranges", EditorStyles.miniButton))
                {
                    _values = FuzzySystemView.Midpoints(system);
                    _explanation = system.Explain(_values);
                }

                EditorGUILayout.Space();
                _view.DrawRules(system, _explanation);
                EditorGUILayout.Space();
                _view.DrawOutputs(system, _explanation);
            }
        }

        private void OnEnable()
        {
            _format = serializedObject.FindProperty("format");
            _integrationMode = serializedObject.FindProperty("integrationMode");
            _source = serializedObject.FindProperty("source");
        }

        private static void DrawError(FuzzySystemAsset asset)
        {
            EditorGUILayout.HelpBox(asset.Error, MessageType.Error);
            var line = asset.ErrorLine;
            if (line <= 0)
            {
                return;
            }

            var lines = asset.Source.Split('\n');
            if (line <= lines.Length)
            {
                EditorGUILayout.LabelField($"Line {line}", lines[line - 1].TrimEnd('\r'), EditorStyles.wordWrappedMiniLabel);
            }
        }
    }
}
