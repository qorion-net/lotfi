using System;

namespace Lotfi;

/// <summary>Configures an input variable: its terms and its <see cref="OutOfRangePolicy"/>.</summary>
public sealed class InputVariableBuilder : VariableBuilder<InputVariableBuilder>
{
    internal InputVariableBuilder(string name, double min, double max)
        : base("Input", name, min, max)
    {
    }

    internal OutOfRangePolicy Policy { get; private set; }

    /// <summary>Sets what happens to values outside the range (default <see cref="OutOfRangePolicy.Clamp"/>).</summary>
    /// <param name="policy">The policy.</param>
    /// <returns>This builder.</returns>
    public InputVariableBuilder OutOfRange(OutOfRangePolicy policy)
    {
        if (policy is not (OutOfRangePolicy.Clamp or OutOfRangePolicy.Allow or OutOfRangePolicy.Throw))
        {
            throw new ArgumentOutOfRangeException(nameof(policy), policy, "Unknown out-of-range policy.");
        }

        Policy = policy;
        return this;
    }

    internal InputVariableBuilder Clone()
    {
        var copy = new InputVariableBuilder(Name, Min, Max) { Policy = Policy };
        copy.CopyContentsFrom(this);
        return copy;
    }
}
