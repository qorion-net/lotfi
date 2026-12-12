using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lotfi.Unity
{
    /// <summary>
    /// Runs a fuzzy model on a GameObject: set named inputs, evaluate, read named outputs. Evaluation uses the
    /// allocation-free span API with the brain's own workspace, so the per-frame path allocates nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Set inputs with <see cref="SetInput(string, float)"/> (or, faster, with an index from <see cref="FindInput"/>),
    /// then read <see cref="GetOutput(string)"/> after an evaluation. In <see cref="FuzzyBrainUpdateMode.EveryFrame"/> and
    /// <see cref="FuzzyBrainUpdateMode.Interval"/> mode the brain evaluates in <c>Update</c> with execution order 100,
    /// after scripts with the default order, so inputs set in <c>Update</c> are used in the same frame; read the outputs in
    /// <c>LateUpdate</c>, in the next frame, or from the <see cref="Evaluated"/> event.
    /// </para>
    /// <para>
    /// Outputs are NaN until the first evaluation and while the model is missing or invalid; <see cref="Evaluate"/> logs such a problem once.
    /// <see cref="ExplainLastEvaluation"/> returns a full trace of the latest evaluation for debugging; it allocates.
    /// Use the brain from the main thread.
    /// </para>
    /// </remarks>
    [AddComponentMenu("Lotfi/Fuzzy Brain")]
    [DefaultExecutionOrder(100)]
    [HelpURL("https://github.com/qorion-net/lotfi/blob/main/unity/net.qorion.lotfi/Documentation~/index.md#fuzzybrain")]
    public sealed class FuzzyBrain : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("The fuzzy model: an imported .fll or .fis file, or a Fuzzy System asset.")]
        private FuzzySystemAsset model;

        [SerializeField]
        [Tooltip("Every Frame and Interval evaluate in Update, after scripts with the default execution order; Manual waits for Evaluate().")]
        private FuzzyBrainUpdateMode updateMode = FuzzyBrainUpdateMode.EveryFrame;

        [SerializeField]
        [Min(0.001f)]
        [Tooltip("Seconds between evaluations in Interval mode.")]
        private float interval = 0.1f;

        [SerializeField]
        [Tooltip("Count the interval in unscaled time, so the brain keeps evaluating while Time.timeScale is 0.")]
        private bool unscaledTime;

        [SerializeField]
        [Tooltip("Input values used until a script calls SetInput, by input name; inputs not listed start at the middle of their range.")]
        private List<FuzzyBrainInput> initialInputs = new List<FuzzyBrainInput>();

        [SerializeField]
        [Tooltip("Invoked after every evaluation, with this brain as the argument.")]
        private FuzzyBrainEvent evaluated = new FuzzyBrainEvent();

        [NonSerialized]
        private FuzzySystemAsset _boundModel;

        [NonSerialized]
        private FuzzySystem _system;

        [NonSerialized]
        private FuzzyWorkspace _workspace;

        [NonSerialized]
        private double[] _inputs = Array.Empty<double>();

        [NonSerialized]
        private double[] _evaluatedInputs = Array.Empty<double>();

        [NonSerialized]
        private double[] _outputs = Array.Empty<double>();

        [NonSerialized]
        private Explanation _explanation;

        [NonSerialized]
        private long _evaluationCount;

        [NonSerialized]
        private float _timer;

        [NonSerialized]
        private bool _problemReported;

        /// <summary>Raised after every evaluation, before <see cref="OnEvaluated"/>.</summary>
        public event Action<FuzzyBrain> Evaluated;

        /// <summary>The fuzzy model. Setting it rebinds the brain (inputs keep their values where the names match).</summary>
        public FuzzySystemAsset Model
        {
            get => model;
            set
            {
                model = value;
                _problemReported = false;
            }
        }

        /// <summary>When the brain evaluates by itself.</summary>
        public FuzzyBrainUpdateMode UpdateMode
        {
            get => updateMode;
            set => updateMode = value;
        }

        /// <summary>Seconds between evaluations in <see cref="FuzzyBrainUpdateMode.Interval"/> mode (at least 0.001).</summary>
        public float Interval
        {
            get => interval;
            set => interval = Mathf.Max(0.001f, value);
        }

        /// <summary>Whether the interval is counted in unscaled time.</summary>
        public bool UseUnscaledTime
        {
            get => unscaledTime;
            set => unscaledTime = value;
        }

        /// <summary>The Unity event invoked after every evaluation (wire it up in the Inspector).</summary>
        public FuzzyBrainEvent OnEvaluated => evaluated;

        /// <summary>The input values set in the Inspector, used when the brain binds to its model.</summary>
        public IReadOnlyList<FuzzyBrainInput> InitialInputs => initialInputs;

        /// <summary>Whether the model is assigned and compiles.</summary>
        public bool IsReady => EnsureBound(false);

        /// <summary>The compiled model, or <c>null</c> when it is missing or invalid.</summary>
        public FuzzySystem System => EnsureBound(false) ? _system : null;

        /// <summary>The number of evaluations since the brain was bound to its current model.</summary>
        public long EvaluationCount => _evaluationCount;

        /// <summary>The number of input variables (0 when not ready).</summary>
        public int InputCount => EnsureBound(false) ? _inputs.Length : 0;

        /// <summary>The number of output variables (0 when not ready).</summary>
        public int OutputCount => EnsureBound(false) ? _outputs.Length : 0;

        /// <summary>The current input values in the model's declared order (empty when not ready).</summary>
        public ReadOnlySpan<double> InputValues => EnsureBound(false) ? _inputs : ReadOnlySpan<double>.Empty;

        /// <summary>The outputs of the latest evaluation in the model's declared order (NaN before the first one; empty when not ready).</summary>
        public ReadOnlySpan<double> OutputValues => EnsureBound(false) ? _outputs : ReadOnlySpan<double>.Empty;

        /// <summary>The index of an input variable, for the fast index-based overloads.</summary>
        /// <param name="inputName">The input variable name (case-sensitive).</param>
        /// <returns>The index, or −1 when the model has no such input or is not ready.</returns>
        public int FindInput(string inputName) => EnsureBound(false) ? _system.Inputs.IndexOf(inputName) : -1;

        /// <summary>The index of an output variable, for the fast index-based overloads.</summary>
        /// <param name="outputName">The output variable name (case-sensitive).</param>
        /// <returns>The index, or −1 when the model has no such output or is not ready.</returns>
        public int FindOutput(string outputName) => EnsureBound(false) ? _system.Outputs.IndexOf(outputName) : -1;

        /// <summary>The name of an input variable.</summary>
        /// <param name="index">An index from 0 to <see cref="InputCount"/> − 1.</param>
        /// <returns>The name.</returns>
        public string GetInputName(int index) => CheckBound().Inputs[index].Name;

        /// <summary>The name of an output variable.</summary>
        /// <param name="index">An index from 0 to <see cref="OutputCount"/> − 1.</param>
        /// <returns>The name.</returns>
        public string GetOutputName(int index) => CheckBound().Outputs[index].Name;

        /// <summary>Sets an input by name; takes effect at the next evaluation. Ignored while the model is missing or invalid.</summary>
        /// <param name="inputName">The input variable name (case-sensitive).</param>
        /// <param name="value">The value; out-of-range values follow the variable's out-of-range policy.</param>
        /// <exception cref="ArgumentException">The model has no input with that name.</exception>
        public void SetInput(string inputName, float value) => SetInput(inputName, (double)value);

        /// <summary>Sets an input by name in double precision; takes effect at the next evaluation.</summary>
        /// <param name="inputName">The input variable name (case-sensitive).</param>
        /// <param name="value">The value; out-of-range values follow the variable's out-of-range policy.</param>
        /// <exception cref="ArgumentException">The model has no input with that name.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The value is outside the range of a variable whose policy is <see cref="OutOfRangePolicy.Throw"/>.</exception>
        public void SetInput(string inputName, double value)
        {
            if (EnsureBound(false))
            {
                SetChecked(RequireIndex(_system.Inputs.IndexOf(inputName), inputName, "input", _system.Inputs.Names, nameof(inputName)), value);
            }
        }

        /// <summary>Sets an input by index (see <see cref="FindInput"/>); takes effect at the next evaluation.</summary>
        /// <param name="index">An index from 0 to <see cref="InputCount"/> − 1.</param>
        /// <param name="value">The value.</param>
        public void SetInput(int index, float value) => SetInput(index, (double)value);

        /// <summary>Sets an input by index in double precision; takes effect at the next evaluation.</summary>
        /// <param name="index">An index from 0 to <see cref="InputCount"/> − 1.</param>
        /// <param name="value">The value.</param>
        /// <exception cref="ArgumentOutOfRangeException">The index is invalid, or the value is outside the range of a variable whose policy is <see cref="OutOfRangePolicy.Throw"/>.</exception>
        public void SetInput(int index, double value)
        {
            if (EnsureBound(false))
            {
                SetChecked(index, value);
            }
        }

        /// <summary>The current value of an input.</summary>
        /// <param name="inputName">The input variable name (case-sensitive).</param>
        /// <returns>The value, or NaN while the model is missing or invalid.</returns>
        /// <exception cref="ArgumentException">The model has no input with that name.</exception>
        public float GetInput(string inputName) =>
            EnsureBound(false) ? (float)_inputs[RequireIndex(_system.Inputs.IndexOf(inputName), inputName, "input", _system.Inputs.Names, nameof(inputName))] : float.NaN;

        /// <summary>The current value of an input.</summary>
        /// <param name="index">An index from 0 to <see cref="InputCount"/> − 1.</param>
        /// <returns>The value, or NaN while the model is missing or invalid.</returns>
        public float GetInput(int index) => EnsureBound(false) ? (float)_inputs[index] : float.NaN;

        /// <summary>The value of an output after the latest evaluation.</summary>
        /// <param name="outputName">The output variable name (case-sensitive).</param>
        /// <returns>The value; NaN before the first evaluation and while the model is missing or invalid.</returns>
        /// <exception cref="ArgumentException">The model has no output with that name.</exception>
        public float GetOutput(string outputName) =>
            EnsureBound(false) ? (float)_outputs[RequireIndex(_system.Outputs.IndexOf(outputName), outputName, "output", _system.Outputs.Names, nameof(outputName))] : float.NaN;

        /// <summary>The value of an output after the latest evaluation.</summary>
        /// <param name="index">An index from 0 to <see cref="OutputCount"/> − 1.</param>
        /// <returns>The value; NaN before the first evaluation and while the model is missing or invalid.</returns>
        public float GetOutput(int index) => EnsureBound(false) ? (float)_outputs[index] : float.NaN;

        /// <summary>Reads an output if the model has it.</summary>
        /// <param name="outputName">The output variable name (case-sensitive).</param>
        /// <param name="value">The value after the latest evaluation (NaN before the first one).</param>
        /// <returns><c>true</c> when the model is ready and has an output with that name.</returns>
        public bool TryGetOutput(string outputName, out float value)
        {
            var index = FindOutput(outputName);
            value = index >= 0 ? (float)_outputs[index] : float.NaN;
            return index >= 0;
        }

        /// <summary>
        /// Evaluates the model with the current inputs, then raises <see cref="Evaluated"/> and <see cref="OnEvaluated"/>.
        /// Allocates nothing. Does nothing (and logs the problem once) while the model is missing or invalid.
        /// </summary>
        public void Evaluate()
        {
            if (!EnsureBound(true))
            {
                return;
            }

            _system.Evaluate(_inputs, _outputs, _workspace);
            _inputs.AsSpan().CopyTo(_evaluatedInputs);
            _explanation = null;
            _evaluationCount++;
            Evaluated?.Invoke(this);
            evaluated.Invoke(this);
        }

        /// <summary>
        /// A full trace of the latest evaluation: term degrees, rule activations, aggregated output sets. Computed on the
        /// first call after each evaluation and then cached; it allocates, so use it for debugging and tools.
        /// </summary>
        /// <returns>The explanation, or <c>null</c> before the first evaluation or while the model is missing or invalid.</returns>
        public Explanation ExplainLastEvaluation()
        {
            if (!EnsureBound(false) || _evaluationCount == 0)
            {
                return null;
            }

            return _explanation ?? (_explanation = _system.Explain(_evaluatedInputs));
        }

        private static int RequireIndex(int index, string variableName, string role, IReadOnlyList<string> names, string parameterName)
        {
            if (index < 0)
            {
                throw new ArgumentException(
                    $"The model has no {role} named '{variableName}'; its {role}s are {string.Join(", ", names)}.",
                    parameterName);
            }

            return index;
        }

        /// <summary>Stores an input; a value that the variable's <see cref="OutOfRangePolicy.Throw"/> policy rejects fails here, at the caller, rather than later in <c>Update</c>.</summary>
        private void SetChecked(int index, double value)
        {
            var variable = _system.Inputs[index];
            if (variable.OutOfRange == OutOfRangePolicy.Throw && (value < variable.Min || value > variable.Max))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value,
                    FormattableString.Invariant($"Input '{variable.Name}' must be in [{variable.Min}, {variable.Max}] (its out-of-range policy is Throw)."));
            }

            _inputs[index] = value;
        }

        private void OnEnable() => _timer = interval;

        private void OnValidate()
        {
            interval = Mathf.Max(0.001f, interval);
            _problemReported = false;
        }

        private void Update()
        {
            switch (updateMode)
            {
                case FuzzyBrainUpdateMode.EveryFrame:
                    Evaluate();
                    break;
                case FuzzyBrainUpdateMode.Interval:
                    _timer += unscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                    if (_timer >= interval)
                    {
                        _timer = Mathf.Min(_timer - interval, interval);
                        Evaluate();
                    }

                    break;
            }
        }

        private FuzzySystem CheckBound()
        {
            if (!EnsureBound(false))
            {
                throw new InvalidOperationException($"The FuzzyBrain on '{name}' has no valid model.");
            }

            return _system;
        }

        /// <summary>Binds to the model's current system when needed; optionally reports a missing or invalid model (once).</summary>
        private bool EnsureBound(bool reportProblems)
        {
            if (model == null)
            {
                Unbind();
                if (reportProblems)
                {
                    Report("has no model; assign an imported .fll or .fis file or a Fuzzy System asset.");
                }

                return false;
            }

            if (!model.TryGetSystem(out var system))
            {
                Unbind();
                if (reportProblems)
                {
                    Report($"uses the fuzzy model '{model.name}', which does not compile: {model.Error}");
                }

                return false;
            }

            if (!ReferenceEquals(system, _system) || !ReferenceEquals(model, _boundModel))
            {
                Bind(system);
            }

            return true;
        }

        private void Bind(FuzzySystem system)
        {
            var previous = _system;
            var previousInputs = _inputs;
            var inputs = new double[system.Inputs.Count];
            for (var i = 0; i < inputs.Length; i++)
            {
                var variable = system.Inputs[i];
                var kept = previous == null ? -1 : previous.Inputs.IndexOf(variable.Name);
                inputs[i] = kept >= 0 ? previousInputs[kept] : InitialValue(variable);
            }

            var outputs = new double[system.Outputs.Count];
            outputs.AsSpan().Fill(double.NaN);
            _boundModel = model;
            _system = system;
            _workspace = system.CreateWorkspace();
            _inputs = inputs;
            _evaluatedInputs = new double[inputs.Length];
            _outputs = outputs;
            _explanation = null;
            _evaluationCount = 0;
            _problemReported = false;
        }

        private double InitialValue(InputVariable variable)
        {
            foreach (var input in initialInputs)
            {
                if (string.Equals(input.Name, variable.Name, StringComparison.Ordinal))
                {
                    return input.Value;
                }
            }

            return 0.5 * (variable.Min + variable.Max);
        }

        private void Unbind()
        {
            if (_system == null)
            {
                return;
            }

            _boundModel = null;
            _system = null;
            _workspace = null;
            _inputs = Array.Empty<double>();
            _evaluatedInputs = Array.Empty<double>();
            _outputs = Array.Empty<double>();
            _explanation = null;
            _evaluationCount = 0;
        }

        private void Report(string problem)
        {
            if (_problemReported)
            {
                return;
            }

            _problemReported = true;
            Debug.LogError($"The FuzzyBrain on '{name}' {problem}", this);
        }
    }
}
