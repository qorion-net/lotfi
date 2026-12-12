using System;
using System.Collections.Generic;
using System.Linq;
using Lotfi.Internal;

namespace Lotfi;

public sealed partial class FuzzySystem
{
    private const int StackInputLimit = 64;

    /// <summary>Evaluates the system for named inputs; every input needs exactly one value.</summary>
    /// <param name="inputs">For example <c>("service", 3.0), ("food", 8.0)</c>.</param>
    /// <returns>The crisp outputs.</returns>
    /// <exception cref="ArgumentException">An input is unknown, repeated or missing.</exception>
    public FuzzyResult Evaluate(params (string Name, double Value)[] inputs)
    {
        Guard.NotNull(inputs);
        var values = new double[_inputs.Length];
        MapNamedInputs(inputs, values);
        return EvaluateToResult(values);
    }

    /// <summary>Evaluates the system for named inputs; every input needs exactly one value.</summary>
    /// <param name="inputs">A value for every input variable, keyed by name.</param>
    /// <returns>The crisp outputs.</returns>
    /// <exception cref="ArgumentException">An input is unknown or missing.</exception>
    public FuzzyResult Evaluate(IReadOnlyDictionary<string, double> inputs)
    {
        Guard.NotNull(inputs);
        var values = new double[_inputs.Length];
        MapNamedInputs(inputs.Select(p => (p.Key, p.Value)), values);
        return EvaluateToResult(values);
    }

    /// <summary>Evaluates the system for positional inputs.</summary>
    /// <param name="inputs">One value per input variable, in declared order.</param>
    /// <returns>The crisp outputs.</returns>
    /// <exception cref="ArgumentException">The number of values does not match the number of inputs.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An input with <see cref="OutOfRangePolicy.Throw"/> is out of range.</exception>
    public FuzzyResult Evaluate(ReadOnlySpan<double> inputs) => EvaluateToResult(inputs);

    /// <summary>Evaluates the system for positional inputs, e.g. <c>system.Evaluate(3.0, 8.0)</c>.</summary>
    /// <param name="inputs">One value per input variable, in declared order.</param>
    /// <returns>The crisp outputs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inputs"/> is null.</exception>
    /// <exception cref="ArgumentException">The number of values does not match the number of inputs.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An input with <see cref="OutOfRangePolicy.Throw"/> is out of range.</exception>
    public FuzzyResult Evaluate(params double[] inputs) => EvaluateToResult(Guard.NotNull(inputs));

    /// <summary>
    /// Evaluates the system without allocating, using an internal pool of workspaces. Thread-safe.
    /// </summary>
    /// <param name="inputs">One value per input variable, in declared order. A NaN input makes every output NaN.</param>
    /// <param name="outputs">Receives one value per output variable, in declared order (may be longer).</param>
    /// <exception cref="ArgumentException">A span has the wrong length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An input with <see cref="OutOfRangePolicy.Throw"/> is out of range.</exception>
    public void Evaluate(ReadOnlySpan<double> inputs, Span<double> outputs)
    {
        CheckLengths(inputs, outputs);
        var workspace = _pool.Rent();
        try
        {
            EvaluateCore(inputs, outputs, workspace);
        }
        finally
        {
            Engine.WorkspacePool.Return(workspace);
        }
    }

    /// <summary>Evaluates the system without allocating, using the caller's workspace.</summary>
    /// <param name="inputs">One value per input variable, in declared order. A NaN input makes every output NaN.</param>
    /// <param name="outputs">Receives one value per output variable, in declared order (may be longer).</param>
    /// <param name="workspace">A workspace from <see cref="CreateWorkspace"/>, used by one thread at a time.</param>
    /// <exception cref="ArgumentException">A span has the wrong length, or the workspace belongs to another system.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An input with <see cref="OutOfRangePolicy.Throw"/> is out of range.</exception>
    public void Evaluate(ReadOnlySpan<double> inputs, Span<double> outputs, FuzzyWorkspace workspace)
    {
        Guard.NotNull(workspace);
        if (!ReferenceEquals(workspace.System, this))
        {
            throw new ArgumentException("The workspace was created by a different FuzzySystem; use this system's CreateWorkspace().", nameof(workspace));
        }

        CheckLengths(inputs, outputs);
        EvaluateCore(inputs, outputs, workspace);
    }

    private FuzzyResult EvaluateToResult(ReadOnlySpan<double> inputs)
    {
        var outputs = new double[_outputs.Length];
        Evaluate(inputs, outputs);
        return new FuzzyResult(this, outputs);
    }

    private void EvaluateCore(ReadOnlySpan<double> inputs, Span<double> outputs, FuzzyWorkspace workspace)
    {
        foreach (var value in inputs)
        {
            if (double.IsNaN(value))
            {
                outputs.Slice(0, _outputs.Length).Fill(double.NaN);
                return;
            }
        }

        var admitted = workspace.Inputs;
        for (var i = 0; i < admitted.Length; i++)
        {
            admitted[i] = _inputs[i].Admit(inputs[i], nameof(inputs));
        }

        Fire(admitted, workspace);
        var activations = workspace.Activations;
        for (var o = 0; o < _pipelines.Length; o++)
        {
            var fired = _pipelines[o].TryEvaluate(activations, admitted, workspace, out var value);
            outputs[o] = Finish(_outputs[o], fired ? value : _outputs[o].DefaultValue);
        }
    }

    /// <summary>Fuzzifies the referenced (input, term) pairs and computes every rule activation.</summary>
    private void Fire(ReadOnlySpan<double> admitted, FuzzyWorkspace workspace)
    {
        var memberships = workspace.Memberships;
        for (var s = 0; s < memberships.Length; s++)
        {
            memberships[s] = _slotFunctions[s].Evaluate(admitted[_slotInputs[s]]);
        }

        var activations = workspace.Activations;
        for (var r = 0; r < activations.Length; r++)
        {
            activations[r] = _antecedents[r].Evaluate(memberships) * _weights[r];
        }
    }

    private static double Finish(OutputVariable output, double value) =>
        output.ClampToRange ? Math.Min(Math.Max(value, output.Min), output.Max) : value;

    private void CheckLengths(ReadOnlySpan<double> inputs, Span<double> outputs)
    {
        if (inputs.Length != _inputs.Length)
        {
            throw new ArgumentException($"Expected {_inputs.Length} input value(s) in declared order ({string.Join(", ", Inputs.Names)}), but got {inputs.Length}.", nameof(inputs));
        }

        if (outputs.Length < _outputs.Length)
        {
            throw new ArgumentException($"The output span needs room for {_outputs.Length} value(s) ({string.Join(", ", Outputs.Names)}), but has {outputs.Length}.", nameof(outputs));
        }
    }

    private void MapNamedInputs(IEnumerable<(string Name, double Value)> inputs, Span<double> values)
    {
        Span<bool> seen = _inputs.Length <= StackInputLimit ? stackalloc bool[_inputs.Length] : new bool[_inputs.Length];
        foreach (var (name, value) in inputs)
        {
            var index = name is null ? -1 : Inputs.IndexOf(name);
            if (index < 0)
            {
                var hint = name is not null && Outputs.Contains(name)
                    ? $" '{name}' is an output variable."
                    : Suggestions.Sentence(Suggestions.Closest(name ?? string.Empty, Inputs.Names));
                throw new ArgumentException($"Unknown input '{name}'.{hint}", nameof(inputs));
            }

            if (seen[index])
            {
                throw new ArgumentException($"Input '{name}' is given more than once.", nameof(inputs));
            }

            seen[index] = true;
            values[index] = value;
        }

        var missing = new List<string>();
        for (var i = 0; i < seen.Length; i++)
        {
            if (!seen[i])
            {
                missing.Add(_inputs[i].Name);
            }
        }

        if (missing.Count > 0)
        {
            throw new ArgumentException($"Missing value for input(s) {string.Join(", ", missing.Select(m => $"'{m}'"))}; every input needs a value.", nameof(inputs));
        }
    }
}
