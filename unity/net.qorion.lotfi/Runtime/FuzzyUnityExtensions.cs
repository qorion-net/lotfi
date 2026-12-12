using System;

namespace Lotfi.Unity
{
    /// <summary>
    /// Single-precision conveniences for Lotfi, which computes in double precision: evaluate with <c>float</c> spans
    /// without allocating, read results as <c>float</c>, and map values to and from a variable's range.
    /// </summary>
    public static class FuzzyUnityExtensions
    {
        /// <summary>Inputs and outputs up to this count are converted on the stack; larger systems allocate scratch arrays.</summary>
        private const int StackLimit = 64;

        /// <summary>Evaluates with <c>float</c> inputs and outputs, without allocating, using the caller's workspace.</summary>
        /// <param name="system">The system.</param>
        /// <param name="inputs">One value per input variable, in declared order.</param>
        /// <param name="outputs">Receives one value per output variable, in declared order (may be longer).</param>
        /// <param name="workspace">A workspace from <see cref="FuzzySystem.CreateWorkspace"/>, used by one thread at a time.</param>
        /// <exception cref="ArgumentNullException"><paramref name="system"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A span has the wrong length, or the workspace belongs to another system.</exception>
        public static void Evaluate(this FuzzySystem system, ReadOnlySpan<float> inputs, Span<float> outputs, FuzzyWorkspace workspace)
        {
            if (system == null)
            {
                throw new ArgumentNullException(nameof(system));
            }

            var outputCount = Math.Min(outputs.Length, system.Outputs.Count);
            Span<double> wideInputs = inputs.Length <= StackLimit ? stackalloc double[inputs.Length] : new double[inputs.Length];
            Span<double> wideOutputs = outputs.Length <= StackLimit ? stackalloc double[outputs.Length] : new double[outputs.Length];
            for (var i = 0; i < inputs.Length; i++)
            {
                wideInputs[i] = inputs[i];
            }

            system.Evaluate(wideInputs, wideOutputs, workspace);
            for (var o = 0; o < outputCount; o++)
            {
                outputs[o] = (float)wideOutputs[o];
            }
        }

        /// <summary>Evaluates with <c>float</c> inputs and outputs, without allocating, using the system's internal workspace pool. Thread-safe.</summary>
        /// <param name="system">The system.</param>
        /// <param name="inputs">One value per input variable, in declared order.</param>
        /// <param name="outputs">Receives one value per output variable, in declared order (may be longer).</param>
        /// <exception cref="ArgumentNullException"><paramref name="system"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A span has the wrong length.</exception>
        public static void Evaluate(this FuzzySystem system, ReadOnlySpan<float> inputs, Span<float> outputs)
        {
            if (system == null)
            {
                throw new ArgumentNullException(nameof(system));
            }

            var outputCount = Math.Min(outputs.Length, system.Outputs.Count);
            Span<double> wideInputs = inputs.Length <= StackLimit ? stackalloc double[inputs.Length] : new double[inputs.Length];
            Span<double> wideOutputs = outputs.Length <= StackLimit ? stackalloc double[outputs.Length] : new double[outputs.Length];
            for (var i = 0; i < inputs.Length; i++)
            {
                wideInputs[i] = inputs[i];
            }

            system.Evaluate(wideInputs, wideOutputs);
            for (var o = 0; o < outputCount; o++)
            {
                outputs[o] = (float)wideOutputs[o];
            }
        }

        /// <summary>An output value as a <c>float</c>.</summary>
        /// <param name="result">The result of an evaluation.</param>
        /// <param name="outputName">The output variable name.</param>
        /// <returns>The value.</returns>
        /// <exception cref="ArgumentException">No output has that name.</exception>
        public static float GetFloat(this FuzzyResult result, string outputName) => (float)result[outputName];

        /// <summary>An output value as a <c>float</c>.</summary>
        /// <param name="result">The result of an evaluation.</param>
        /// <param name="index">A zero-based output index (declared order).</param>
        /// <returns>The value.</returns>
        public static float GetFloat(this FuzzyResult result, int index) => (float)result[index];

        /// <summary>Where a value lies in the variable's range, like <c>Mathf.InverseLerp(Min, Max, value)</c>.</summary>
        /// <param name="variable">The variable.</param>
        /// <param name="value">The value.</param>
        /// <returns>0 at <see cref="Variable.Min"/>, 1 at <see cref="Variable.Max"/>, clamped to [0, 1].</returns>
        public static float InverseLerp(this Variable variable, double value)
        {
            if (variable == null)
            {
                throw new ArgumentNullException(nameof(variable));
            }

            var t = (value - variable.Min) / (variable.Max - variable.Min);
            return (float)(t < 0 ? 0 : t > 1 ? 1 : t);
        }

        /// <summary>The value at a fraction of the variable's range, like <c>Mathf.Lerp(Min, Max, t)</c>.</summary>
        /// <param name="variable">The variable.</param>
        /// <param name="t">0 for <see cref="Variable.Min"/>, 1 for <see cref="Variable.Max"/>; clamped to [0, 1].</param>
        /// <returns>The value.</returns>
        public static float Lerp(this Variable variable, float t)
        {
            if (variable == null)
            {
                throw new ArgumentNullException(nameof(variable));
            }

            var clamped = t < 0 ? 0 : t > 1 ? 1 : t;
            return (float)(variable.Min + ((variable.Max - variable.Min) * clamped));
        }
    }
}
