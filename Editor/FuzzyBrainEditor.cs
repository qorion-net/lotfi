using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Lotfi.Unity.Editor
{
    /// <summary>
    /// The inspector of a <see cref="FuzzyBrain"/>: initial input values as sliders in Edit Mode, and in Play Mode a live
    /// view of the current inputs, every rule's activation and the outputs with their aggregated sets.
    /// </summary>
    [CustomEditor(typeof(FuzzyBrain))]
    internal sealed class FuzzyBrainEditor : UnityEditor.Editor
    {
        private readonly FuzzySystemView _view = new FuzzySystemView();
        private SerializedProperty _model;
        private SerializedProperty _updateMode;
        private SerializedProperty _interval;
        private SerializedProperty _unscaledTime;
        private SerializedProperty _initialInputs;
        private SerializedProperty _evaluated;
        private double[] _live = Array.Empty<double>();

        // What the live view last painted, so that it is painted again only when something it shows has changed.
        private bool _painted;
        private long _paintedEvaluations;
        private FuzzySystem _paintedSystem;
        private FuzzySystemAsset _paintedModel;
        private FuzzyBrainUpdateMode _paintedMode;
        private double[] _paintedInputs = Array.Empty<double>();

        /// <inheritdoc />
        /// <remarks>
        /// In Play Mode the live view follows the brain, but a pass costs a few milliseconds, so the Inspector repaints only
        /// once the brain has evaluated again, been bound to another model or been given other inputs since the last one.
        /// </remarks>
        public override bool RequiresConstantRepaint() => Application.isPlaying && !ShowsCurrentState();

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(_model);
            EditorGUILayout.PropertyField(_updateMode);
            if (_updateMode.enumValueIndex == (int)FuzzyBrainUpdateMode.Interval)
            {
                EditorGUILayout.PropertyField(_interval);
                EditorGUILayout.PropertyField(_unscaledTime);
            }

            var asset = _model.objectReferenceValue as FuzzySystemAsset;
            var painted = _painted;
            _painted = false;
            EditorGUILayout.Space();
            if (asset == null)
            {
                EditorGUILayout.HelpBox("Assign a model: drop a .fll or .fis file into the project, or create one with Assets › Create › Lotfi › Fuzzy System.", MessageType.Info);
            }
            else if (!asset.TryGetSystem(out var system))
            {
                EditorGUILayout.HelpBox($"The model '{asset.name}' does not compile: {asset.Error}", MessageType.Error);
            }
            else if (Application.isPlaying)
            {
                // Kept by a pass that is not a repaint; set again by a repaint of the live view.
                _painted = painted && Event.current.type != EventType.Repaint;
                DrawLiveView((FuzzyBrain)target, system);
            }
            else
            {
                DrawInitialInputs(system);
            }

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(_evaluated);
            serializedObject.ApplyModifiedProperties();
        }

        private void OnEnable()
        {
            _model = serializedObject.FindProperty("model");
            _updateMode = serializedObject.FindProperty("updateMode");
            _interval = serializedObject.FindProperty("interval");
            _unscaledTime = serializedObject.FindProperty("unscaledTime");
            _initialInputs = serializedObject.FindProperty("initialInputs");
            _evaluated = serializedObject.FindProperty("evaluated");
        }

        private void DrawInitialInputs(FuzzySystem system)
        {
            EditorGUILayout.LabelField("Initial inputs", EditorStyles.boldLabel);
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var variable in system.Inputs)
            {
                known.Add(variable.Name);
                var element = FindInitialInput(variable.Name);
                var current = element == null ? (float)(0.5 * (variable.Min + variable.Max)) : element.FindPropertyRelative("value").floatValue;
                EditorGUI.BeginChangeCheck();
                var value = EditorGUILayout.Slider(variable.Name, current, (float)variable.Min, (float)variable.Max);
                if (!EditorGUI.EndChangeCheck())
                {
                    continue;
                }

                if (element == null)
                {
                    _initialInputs.arraySize++;
                    element = _initialInputs.GetArrayElementAtIndex(_initialInputs.arraySize - 1);
                    element.FindPropertyRelative("name").stringValue = variable.Name;
                }

                element.FindPropertyRelative("value").floatValue = value;
            }

            var unknown = 0;
            for (var i = 0; i < _initialInputs.arraySize; i++)
            {
                if (!known.Contains(_initialInputs.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue))
                {
                    unknown++;
                }
            }

            if (unknown > 0)
            {
                EditorGUILayout.HelpBox($"{unknown} stored initial value(s) name inputs that the model does not have.", MessageType.Warning);
                if (GUILayout.Button("Remove them", EditorStyles.miniButton))
                {
                    for (var i = _initialInputs.arraySize - 1; i >= 0; i--)
                    {
                        if (!known.Contains(_initialInputs.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue))
                        {
                            _initialInputs.DeleteArrayElementAtIndex(i);
                        }
                    }
                }
            }

            EditorGUILayout.HelpBox("Enter Play Mode to watch the inputs, rule activations and outputs live.", MessageType.None);
        }

        private SerializedProperty FindInitialInput(string inputName)
        {
            for (var i = 0; i < _initialInputs.arraySize; i++)
            {
                var element = _initialInputs.GetArrayElementAtIndex(i);
                if (string.Equals(element.FindPropertyRelative("name").stringValue, inputName, StringComparison.Ordinal))
                {
                    return element;
                }
            }

            return null;
        }

        /// <summary>Whether the live view last painted shows the brain as it is now.</summary>
        private bool ShowsCurrentState()
        {
            if (!_painted || !(target is FuzzyBrain brain) || !brain.IsReady || brain.EvaluationCount != _paintedEvaluations || !ReferenceEquals(brain.System, _paintedSystem)
                || !ReferenceEquals(brain.Model, _paintedModel) || brain.UpdateMode != _paintedMode)
            {
                return false;
            }

            var inputs = brain.InputValues;
            if (inputs.Length != _paintedInputs.Length)
            {
                return false;
            }

            for (var i = 0; i < inputs.Length; i++)
            {
                if (BitConverter.DoubleToInt64Bits(inputs[i]) != BitConverter.DoubleToInt64Bits(_paintedInputs[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private void Painted(FuzzyBrain brain)
        {
            _painted = true;
            _paintedEvaluations = brain.EvaluationCount;
            _paintedSystem = brain.System;
            _paintedModel = brain.Model;
            _paintedMode = brain.UpdateMode;
            if (_paintedInputs.Length != _live.Length)
            {
                _paintedInputs = new double[_live.Length];
            }

            Array.Copy(_live, _paintedInputs, _live.Length);
        }

        private void DrawLiveView(FuzzyBrain brain, FuzzySystem system)
        {
            if (!brain.IsReady || !ReferenceEquals(brain.System, system))
            {
                _painted = false;
                EditorGUILayout.HelpBox("The brain binds to its model at its next evaluation.", MessageType.None);
                return;
            }

            var explanation = brain.ExplainLastEvaluation();
            EditorGUILayout.LabelField("Live", explanation == null ? "not evaluated yet" : $"evaluation #{brain.EvaluationCount}", EditorStyles.boldLabel);
            var inputs = brain.InputValues;
            if (_live.Length != inputs.Length)
            {
                _live = new double[inputs.Length];
            }

            inputs.CopyTo(_live);
            if (Event.current.type == EventType.Repaint)
            {
                Painted(brain);
            }

            if (_view.DrawInputs(system, _live, explanation))
            {
                for (var i = 0; i < _live.Length; i++)
                {
                    brain.SetInput(i, _live[i]);
                }
            }

            EditorGUILayout.Space();
            _view.DrawRules(system, explanation);
            EditorGUILayout.Space();
            _view.DrawOutputs(system, explanation);
        }
    }
}
