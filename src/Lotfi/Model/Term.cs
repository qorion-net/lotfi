namespace Lotfi;

/// <summary>A named fuzzy set of a variable, e.g. <c>service is good</c>.</summary>
public sealed class Term
{
    internal Term(string name, string displayName, MembershipFunction function, int index)
    {
        Name = name;
        DisplayName = displayName;
        Function = function;
        Index = index;
    }

    /// <summary>The term name.</summary>
    public string Name { get; }

    /// <summary>
    /// A human-readable name, e.g. the original name of an imported term that is not a valid identifier; the same as
    /// <see cref="Name"/> unless set with <see cref="VariableBuilder{TSelf}.TermDisplayName"/>. Rules use <see cref="Name"/>.
    /// </summary>
    public string DisplayName { get; }

    /// <summary>The membership function.</summary>
    public MembershipFunction Function { get; }

    /// <summary>The position of the term in its variable.</summary>
    public int Index { get; }

    /// <summary>The membership degree of <paramref name="x"/> in this term.</summary>
    /// <param name="x">The crisp value.</param>
    /// <returns>The degree (NaN for NaN).</returns>
    public double Membership(double x) => Function.Evaluate(x);

    /// <summary>For example <c>good: Gaussian 5 1.5</c>.</summary>
    /// <returns>A readable description.</returns>
    public override string ToString() => $"{Name}: {Function}";
}
