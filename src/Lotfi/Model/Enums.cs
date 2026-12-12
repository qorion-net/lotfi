namespace Lotfi;

/// <summary>The inference method of a <see cref="FuzzySystem"/>.</summary>
public enum SystemKind
{
    /// <summary>Fuzzy consequents: implication, aggregation and an integral defuzzifier.</summary>
    Mamdani = 0,

    /// <summary>Takagi–Sugeno: constant or linear consequents combined by a weighted average or sum.</summary>
    Sugeno,

    /// <summary>Monotonic consequents inverted at the rule activation, combined by a weighted average or sum.</summary>
    Tsukamoto,
}

/// <summary>What an input variable does with a value outside its range.</summary>
public enum OutOfRangePolicy
{
    /// <summary>Clamp the value to <c>[Min, Max]</c> (default).</summary>
    Clamp = 0,

    /// <summary>Use the value as is; membership functions are evaluated outside the range.</summary>
    Allow,

    /// <summary>Throw an <see cref="System.ArgumentOutOfRangeException"/>.</summary>
    Throw,
}
