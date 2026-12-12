using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// A Sugeno consequent <c>z = Σ cᵢ·inputᵢ + k</c> over all input variables in declared order (FuzzyLite <c>Linear</c>,
/// MATLAB <c>linear</c>). It depends on every input, not on a single x, so use <see cref="Evaluate(ReadOnlySpan{double})"/>.
/// </summary>
public sealed class Linear : MembershipFunction
{
    private readonly double[] _coefficients;

    /// <summary>Creates the linear function.</summary>
    /// <param name="coefficients">One finite coefficient per input variable, in declared input order.</param>
    /// <param name="constant">The finite constant term <c>k</c>.</param>
    public Linear(ReadOnlySpan<double> coefficients, double constant)
    {
        _coefficients = coefficients.ToArray();
        foreach (var c in _coefficients)
        {
            if (!double.IsFinite(c))
            {
                throw new ArgumentOutOfRangeException(nameof(coefficients), c, $"Linear coefficients must be finite, but got {Format.Number(c)}.");
            }
        }

        Intercept = Guard.Finite(constant);
        Coefficients = Array.AsReadOnly(_coefficients);
        Parameters = Array.AsReadOnly([.. _coefficients, Intercept]);
    }

    /// <summary>The coefficients, one per input variable in declared order.</summary>
    public IReadOnlyList<double> Coefficients { get; }

    /// <summary>The constant term <c>k</c>.</summary>
    public double Intercept { get; }

    /// <inheritdoc />
    public override string TypeName => "Linear";

    /// <summary>The coefficients followed by the constant term (FuzzyLite order).</summary>
    public override IReadOnlyList<double> Parameters { get; }

    /// <summary>Not supported: a linear consequent depends on all inputs. Use <see cref="Evaluate(ReadOnlySpan{double})"/>.</summary>
    /// <param name="x">Unused.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override double Evaluate(double x) =>
        throw new NotSupportedException("A Linear term depends on all input values; call Evaluate(ReadOnlySpan<double> inputs) instead.");

    /// <summary>Computes <c>Σ cᵢ·inputᵢ + k</c>.</summary>
    /// <param name="inputs">The input values in declared input order (one per coefficient).</param>
    /// <returns>The output value.</returns>
    public double Evaluate(ReadOnlySpan<double> inputs)
    {
        if (inputs.Length != _coefficients.Length)
        {
            throw new ArgumentException($"Expected {_coefficients.Length} input values, one per coefficient, but got {inputs.Length}.", nameof(inputs));
        }

        return EvaluateUnchecked(inputs);
    }

    /// <summary>Not supported: a linear consequent is not a fuzzy set.</summary>
    /// <param name="min">Unused.</param>
    /// <param name="max">Unused.</param>
    /// <param name="resolution">Unused.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override PiecewiseLinear ToPiecewiseLinear(double min, double max, int resolution) =>
        throw new NotSupportedException("A Linear term is a Sugeno consequent, not a fuzzy set, and has no piecewise-linear form.");

    /// <summary>Computes the linear output without checking the length (the engine guarantees it).</summary>
    internal double EvaluateUnchecked(ReadOnlySpan<double> inputs)
    {
        var sum = Intercept;
        for (var i = 0; i < _coefficients.Length; i++)
        {
            sum += _coefficients[i] * inputs[i];
        }

        return sum;
    }
}
