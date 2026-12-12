using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi.Membership;

/// <summary>
/// Concave curve (FuzzyLite <c>Concave</c>). For <c>inflection ≤ end</c> it rises as <c>h(e − i) / (2e − i − x)</c> for
/// <c>x &lt; end</c> and is the height beyond; for <c>inflection &gt; end</c> it is mirrored. Half the height is reached
/// at the inflection. Monotonic when the two parameters differ, so usable in Tsukamoto systems.
/// </summary>
public sealed class Concave : MembershipFunction
{
    /// <summary>Creates the concave curve.</summary>
    /// <param name="inflection">Where the membership is half the height (finite).</param>
    /// <param name="end">Where the membership reaches the height (finite).</param>
    /// <param name="height">The height (finite, non-negative; default 1).</param>
    public Concave(double inflection, double end, double height = 1.0)
    {
        Inflection = Guard.Finite(inflection);
        End = Guard.Finite(end);
        Height = Guard.Height(height);
        Parameters = WithHeight(Height, Inflection, End);
    }

    /// <summary>Where the membership is half the height.</summary>
    public double Inflection { get; }

    /// <summary>Where the membership reaches the height.</summary>
    public double End { get; }

    /// <summary>The height.</summary>
    public double Height { get; }

    /// <inheritdoc />
    public override string TypeName => "Concave";

    /// <inheritdoc />
    public override IReadOnlyList<double> Parameters { get; }

    /// <inheritdoc />
    public override bool IsMonotonic => Inflection != End && Height > 0;

    /// <inheritdoc />
    public override double Evaluate(double x)
    {
        if (double.IsNaN(x))
        {
            return double.NaN;
        }

        if (Inflection <= End && x < End)
        {
            return Height * ((End - Inflection) / ((2.0 * End) - Inflection - x));
        }

        if (Inflection >= End && x > End)
        {
            return Height * ((Inflection - End) / (Inflection - (2.0 * End) + x));
        }

        return Height;
    }

    /// <inheritdoc />
    public override double Inverse(double degree, double min, double max)
    {
        if (!IsMonotonic)
        {
            return base.Inverse(degree, min, max);
        }

        var y = Math.Min(Math.Max(degree, 0.0), Height);
        return ClampToRange((Height * (Inflection - End) / y) + (2.0 * End) - Inflection, min, max);
    }

    /// <summary>The half-height point (inflection parameter) and the kink at the end.</summary>
    internal override void AddCharacteristicPoints(List<double> points)
    {
        points.Add(Inflection);
        points.Add(End);
    }
}
