using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>
/// The crisp outputs of one evaluation, readable by name (<c>result["tip"]</c>), by position, or as
/// <see cref="Value"/> for single-output systems; enumerable as <c>(Name, Value)</c> pairs.
/// </summary>
public readonly struct FuzzyResult : IEnumerable<(string Name, double Value)>, IEquatable<FuzzyResult>
{
    private readonly FuzzySystem? _system;
    private readonly double[]? _values;

    internal FuzzyResult(FuzzySystem system, double[] values)
    {
        _system = system;
        _values = values;
    }

    /// <summary>The number of outputs.</summary>
    public int Count => _values?.Length ?? 0;

    /// <summary>The output values in declared order.</summary>
    public ReadOnlySpan<double> Values => _values;

    /// <summary>The single output of a one-output system.</summary>
    /// <exception cref="InvalidOperationException">The system does not have exactly one output.</exception>
    public double Value => Count == 1
        ? _values![0]
        : throw new InvalidOperationException($"Value needs a system with exactly one output, but this result has {Count}; use result[\"name\"] instead.");

    /// <summary>The value of the output at <paramref name="index"/> (declared order).</summary>
    /// <param name="index">A zero-based output index.</param>
    /// <returns>The crisp value.</returns>
    public double this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, $"The index must be in [0, {Count - 1}].");
            }

            return _values![index];
        }
    }

    /// <summary>The value of the output named <paramref name="name"/>.</summary>
    /// <param name="name">The output variable name.</param>
    /// <returns>The crisp value.</returns>
    /// <exception cref="ArgumentException">No output has that name (the message suggests the closest one).</exception>
    public double this[string name]
    {
        get
        {
            var index = _system?.Outputs.IndexOf(name) ?? -1;
            if (index < 0)
            {
                var suggestion = _system is null ? null : Suggestions.Closest(name ?? string.Empty, _system.Outputs.Names);
                throw new ArgumentException($"There is no output named '{name}'.{Suggestions.Sentence(suggestion)}", nameof(name));
            }

            return _values![index];
        }
    }

    /// <summary>Two results are equal when they come from the same system and hold the same values.</summary>
    /// <param name="left">The first result.</param>
    /// <param name="right">The second result.</param>
    /// <returns><c>true</c> when equal.</returns>
    public static bool operator ==(FuzzyResult left, FuzzyResult right) => left.Equals(right);

    /// <summary>Two results differ when they come from different systems or hold different values.</summary>
    /// <param name="left">The first result.</param>
    /// <param name="right">The second result.</param>
    /// <returns><c>true</c> when different.</returns>
    public static bool operator !=(FuzzyResult left, FuzzyResult right) => !left.Equals(right);

    /// <summary>Reads the value of an output if it exists.</summary>
    /// <param name="name">The output variable name.</param>
    /// <param name="value">The crisp value, when found.</param>
    /// <returns><c>true</c> when an output has that name.</returns>
    public bool TryGetValue(string name, out double value)
    {
        var index = _system?.Outputs.IndexOf(name) ?? -1;
        value = index >= 0 ? _values![index] : double.NaN;
        return index >= 0;
    }

    /// <summary>Copies the outputs into a new dictionary keyed by output name.</summary>
    /// <returns>The dictionary.</returns>
    public Dictionary<string, double> ToDictionary()
    {
        var dictionary = new Dictionary<string, double>(Count, StringComparer.Ordinal);
        foreach (var (name, value) in this)
        {
            dictionary[name] = value;
        }

        return dictionary;
    }

    /// <summary>Enumerates <c>(Name, Value)</c> pairs in declared order.</summary>
    /// <returns>The enumerator.</returns>
    public IEnumerator<(string Name, double Value)> GetEnumerator()
    {
        for (var i = 0; i < Count; i++)
        {
            yield return (_system!.Outputs[i].Name, _values![i]);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc />
    public bool Equals(FuzzyResult other) =>
        ReferenceEquals(_system, other._system) && Values.SequenceEqual(other.Values);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is FuzzyResult other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_system);
        foreach (var value in Values)
        {
            hash.Add(value);
        }

        return hash.ToHashCode();
    }

    /// <summary>For example <c>tip = 13.2167</c>, one output per line.</summary>
    /// <returns>A readable description.</returns>
    public override string ToString()
    {
        var text = new StringBuilder();
        foreach (var (name, value) in this)
        {
            if (text.Length > 0)
            {
                text.AppendLine();
            }

            text.Append(name).Append(" = ").Append(Format.Short(value));
        }

        return text.ToString();
    }
}
