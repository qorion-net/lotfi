using System;
using System.Collections.Generic;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>
/// Configures the terms of a variable. Term methods follow the FuzzyLite 6 parameter order and accept an optional
/// <c>height</c> (default 1). Invalid names or parameters throw <see cref="FuzzyDefinitionException"/> immediately.
/// </summary>
/// <typeparam name="TSelf">The concrete builder type, returned for chaining.</typeparam>
public abstract class VariableBuilder<TSelf>
    where TSelf : VariableBuilder<TSelf>
{
    private readonly List<KeyValuePair<string, MembershipFunction>> _terms = [];
    private readonly Dictionary<string, string> _termDisplayNames = new(StringComparer.Ordinal);
    private readonly string _role;
    private string? _displayName;

    private protected VariableBuilder(string role, string name, double min, double max)
    {
        _role = role;
        Name = name;
        SetRange(min, max);
        Terms = new ReadOnlyProjection<KeyValuePair<string, MembershipFunction>, (string, MembershipFunction)>(_terms, t => (t.Key, t.Value));
    }

    /// <summary>The variable name.</summary>
    public string Name { get; }

    /// <summary>The lower end of the range.</summary>
    public double Min { get; private set; }

    /// <summary>The upper end of the range.</summary>
    public double Max { get; private set; }

    /// <summary>The terms added so far, in order, as (name, membership function) pairs (a read-only view).</summary>
    public IReadOnlyList<(string Name, MembershipFunction Function)> Terms { get; }

    internal IReadOnlyList<KeyValuePair<string, MembershipFunction>> TermEntries => _terms;

    /// <summary>The display name of the variable (its name unless set with <see cref="DisplayName"/>).</summary>
    internal string VariableDisplayName => _displayName ?? Name;

    private protected string Label => $"{_role} '{Name}'";

    /// <summary>Changes the range.</summary>
    /// <param name="min">The lower end (finite).</param>
    /// <param name="max">The upper end (finite, greater than <paramref name="min"/>).</param>
    /// <returns>This builder.</returns>
    public TSelf Range(double min, double max)
    {
        SetRange(min, max);
        return (TSelf)this;
    }

    /// <summary>
    /// Sets a human-readable name for the variable, for example the original name of an imported variable that is not
    /// a valid identifier (<c>"Service quality"</c> for <c>Service_quality</c>). Rules always use <see cref="Name"/>;
    /// the display name only describes the variable and has no effect on evaluation.
    /// </summary>
    /// <param name="displayName">Any text, or <c>null</c> to use the variable name again.</param>
    /// <returns>This builder.</returns>
    public TSelf DisplayName(string? displayName)
    {
        _displayName = displayName;
        return (TSelf)this;
    }

    /// <summary>
    /// Sets a human-readable name for a term (see <see cref="DisplayName"/>); it has no effect on evaluation.
    /// </summary>
    /// <param name="termName">The name of a term added earlier.</param>
    /// <param name="displayName">Any text, or <c>null</c> to use the term name again.</param>
    /// <returns>This builder.</returns>
    public TSelf TermDisplayName(string termName, string? displayName)
    {
        if (!_terms.Exists(t => t.Key == termName))
        {
            throw new FuzzyDefinitionException($"{Label} has no term named '{termName}'.{Suggestions.Sentence(Suggestions.Closest(termName ?? string.Empty, _terms.ConvertAll(t => t.Key)))}");
        }

        if (displayName is null)
        {
            _termDisplayNames.Remove(termName);
        }
        else
        {
            _termDisplayNames[termName] = displayName;
        }

        return (TSelf)this;
    }

    /// <summary>Adds a term with any membership function.</summary>
    /// <param name="name">The term name (letters, digits and <c>_</c>; unique within the variable).</param>
    /// <param name="function">The membership function.</param>
    /// <returns>This builder.</returns>
    public TSelf Term(string name, MembershipFunction function)
    {
        Guard.NotNull(function);
        return Add(name, () => function);
    }

    /// <summary>Removes a term.</summary>
    /// <param name="name">The term name.</param>
    /// <returns>This builder.</returns>
    public TSelf RemoveTerm(string name)
    {
        var index = _terms.FindIndex(t => t.Key == name);
        if (index < 0)
        {
            throw new FuzzyDefinitionException($"{Label} has no term named '{name}'.{Suggestions.Sentence(Suggestions.Closest(name ?? string.Empty, _terms.ConvertAll(t => t.Key)))}");
        }

        _terms.RemoveAt(index);
        _termDisplayNames.Remove(name);
        return (TSelf)this;
    }

    /// <summary>Adds a <see cref="Membership.Triangle"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="a">The left vertex (may be −∞).</param>
    /// <param name="b">The top vertex.</param>
    /// <param name="c">The right vertex (may be +∞).</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf Triangle(string name, double a, double b, double c, double height = 1.0) =>
        Add(name, () => MembershipFunction.Triangle(a, b, c, height));

    /// <summary>Adds a <see cref="Membership.Trapezoid"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="a">The bottom-left vertex (may be −∞).</param>
    /// <param name="b">The top-left vertex.</param>
    /// <param name="c">The top-right vertex.</param>
    /// <param name="d">The bottom-right vertex (may be +∞).</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf Trapezoid(string name, double a, double b, double c, double d, double height = 1.0) =>
        Add(name, () => MembershipFunction.Trapezoid(a, b, c, d, height));

    /// <summary>Adds a <see cref="Membership.Gaussian"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="center">The mean.</param>
    /// <param name="sigma">The standard deviation.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf Gaussian(string name, double center, double sigma, double height = 1.0) =>
        Add(name, () => MembershipFunction.Gaussian(center, sigma, height));

    /// <summary>Adds a <see cref="Membership.GaussianProduct"/> (MATLAB <c>gauss2mf</c>).</summary>
    /// <param name="name">The term name.</param>
    /// <param name="center1">The mean of the left Gaussian.</param>
    /// <param name="sigma1">The standard deviation of the left Gaussian.</param>
    /// <param name="center2">The mean of the right Gaussian.</param>
    /// <param name="sigma2">The standard deviation of the right Gaussian.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf GaussianProduct(string name, double center1, double sigma1, double center2, double sigma2, double height = 1.0) =>
        Add(name, () => MembershipFunction.GaussianProduct(center1, sigma1, center2, sigma2, height));

    /// <summary>Adds a <see cref="Membership.Bell"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="center">The centre.</param>
    /// <param name="width">The half width at half height.</param>
    /// <param name="slope">The slope.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf Bell(string name, double center, double width, double slope, double height = 1.0) =>
        Add(name, () => MembershipFunction.Bell(center, width, slope, height));

    /// <summary>Adds a <see cref="Membership.Sigmoid"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="inflection">The point of half height.</param>
    /// <param name="slope">The slope (negative for decreasing).</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf Sigmoid(string name, double inflection, double slope, double height = 1.0) =>
        Add(name, () => MembershipFunction.Sigmoid(inflection, slope, height));

    /// <summary>Adds a <see cref="Membership.SigmoidDifference"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="left">The inflection of the rising sigmoid.</param>
    /// <param name="rising">The slope of the rising sigmoid.</param>
    /// <param name="falling">The slope of the falling sigmoid.</param>
    /// <param name="right">The inflection of the falling sigmoid.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf SigmoidDifference(string name, double left, double rising, double falling, double right, double height = 1.0) =>
        Add(name, () => MembershipFunction.SigmoidDifference(left, rising, falling, right, height));

    /// <summary>Adds a <see cref="Membership.SigmoidProduct"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="left">The inflection of the rising sigmoid.</param>
    /// <param name="rising">The slope of the rising sigmoid.</param>
    /// <param name="falling">The slope of the falling sigmoid.</param>
    /// <param name="right">The inflection of the falling sigmoid.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf SigmoidProduct(string name, double left, double rising, double falling, double right, double height = 1.0) =>
        Add(name, () => MembershipFunction.SigmoidProduct(left, rising, falling, right, height));

    /// <summary>Adds a <see cref="Membership.ZShape"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="start">Where the descent starts.</param>
    /// <param name="end">Where the descent ends.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf ZShape(string name, double start, double end, double height = 1.0) =>
        Add(name, () => MembershipFunction.ZShape(start, end, height));

    /// <summary>Adds a <see cref="Membership.SShape"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="start">Where the ascent starts.</param>
    /// <param name="end">Where the ascent ends.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf SShape(string name, double start, double end, double height = 1.0) =>
        Add(name, () => MembershipFunction.SShape(start, end, height));

    /// <summary>Adds a <see cref="Membership.PiShape"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="bottomLeft">Where the ascent starts.</param>
    /// <param name="topLeft">Where the ascent ends.</param>
    /// <param name="topRight">Where the descent starts.</param>
    /// <param name="bottomRight">Where the descent ends.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf PiShape(string name, double bottomLeft, double topLeft, double topRight, double bottomRight, double height = 1.0) =>
        Add(name, () => MembershipFunction.PiShape(bottomLeft, topLeft, topRight, bottomRight, height));

    /// <summary>Adds a <see cref="Membership.Ramp"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="start">Where the membership is 0.</param>
    /// <param name="end">Where the membership reaches the height.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf Ramp(string name, double start, double end, double height = 1.0) =>
        Add(name, () => MembershipFunction.Ramp(start, end, height));

    /// <summary>Adds a <see cref="Membership.Rectangle"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="start">One end of the interval.</param>
    /// <param name="end">The other end of the interval.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf Rectangle(string name, double start, double end, double height = 1.0) =>
        Add(name, () => MembershipFunction.Rectangle(start, end, height));

    /// <summary>Adds a <see cref="Membership.Cosine"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="center">The centre.</param>
    /// <param name="width">The full width of the support.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf Cosine(string name, double center, double width, double height = 1.0) =>
        Add(name, () => MembershipFunction.Cosine(center, width, height));

    /// <summary>Adds a <see cref="Membership.Concave"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="inflection">Where the membership is half the height.</param>
    /// <param name="end">Where the membership reaches the height.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf Concave(string name, double inflection, double end, double height = 1.0) =>
        Add(name, () => MembershipFunction.Concave(inflection, end, height));

    /// <summary>Adds a <see cref="Membership.Spike"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="center">The centre.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf Spike(string name, double center, double width, double height = 1.0) =>
        Add(name, () => MembershipFunction.Spike(center, width, height));

    /// <summary>Adds a <see cref="Membership.Binary"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="start">Where the step is.</param>
    /// <param name="direction">A value (often ±∞) on the side with full membership.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>This builder.</returns>
    public TSelf Binary(string name, double start, double direction, double height = 1.0) =>
        Add(name, () => MembershipFunction.Binary(start, direction, height));

    /// <summary>Adds a <see cref="Membership.Discrete"/> with height 1.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="points">The points in order of non-decreasing x.</param>
    /// <returns>This builder.</returns>
    public TSelf Discrete(string name, params (double X, double Y)[] points) =>
        Add(name, () => new Membership.Discrete(points));

    /// <summary>Adds a <see cref="Membership.Discrete"/>.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="points">The points in order of non-decreasing x.</param>
    /// <param name="height">The height that scales every y.</param>
    /// <returns>This builder.</returns>
    public TSelf Discrete(string name, IEnumerable<(double X, double Y)> points, double height) =>
        Add(name, () => new Membership.Discrete(points, height));

    /// <summary>Adds a <see cref="Membership.Custom"/> term defined by a delegate.</summary>
    /// <param name="name">The term name.</param>
    /// <param name="function">A pure, thread-safe function returning finite values ≥ 0.</param>
    /// <returns>This builder.</returns>
    public TSelf Custom(string name, Func<double, double> function) =>
        Add(name, () => MembershipFunction.Custom(function));

    private protected TSelf Add(string name, Func<MembershipFunction> create)
    {
        var problem = Identifier.Problem(name);
        if (problem is not null)
        {
            throw new FuzzyDefinitionException($"{Label}: invalid term name: {problem}.");
        }

        if (_terms.Exists(t => t.Key == name))
        {
            throw new FuzzyDefinitionException($"{Label} already has a term named '{name}'.");
        }

        MembershipFunction function;
        try
        {
            function = create();
        }
        catch (ArgumentException exception)
        {
            throw new FuzzyDefinitionException($"{Label}, term '{name}': {Messages.WithoutParameterName(exception)}", exception);
        }

        _terms.Add(new KeyValuePair<string, MembershipFunction>(name, function));
        return (TSelf)this;
    }

    /// <summary>The display name of a term (its name unless set with <see cref="TermDisplayName"/>).</summary>
    internal string TermDisplayNameOf(string termName) =>
        _termDisplayNames.TryGetValue(termName, out var displayName) ? displayName : termName;

    private protected void CopyContentsFrom(VariableBuilder<TSelf> source)
    {
        _terms.AddRange(source._terms);
        foreach (var pair in source._termDisplayNames)
        {
            _termDisplayNames.Add(pair.Key, pair.Value);
        }

        _displayName = source._displayName;
    }

    private void SetRange(double min, double max)
    {
        if (!double.IsFinite(min) || !double.IsFinite(max) || !(min < max))
        {
            throw new FuzzyDefinitionException($"{Label}: the range must be finite with min < max, but is [{Format.Number(min)}, {Format.Number(max)}].");
        }

        // Grid and interpolation arithmetic multiplies the width by small integers; a width that overflows there would
        // silently produce non-finite breakpoints instead of results.
        if (!double.IsFinite((max - min) * Internal.AdaptiveInterpolation.SeedSegments))
        {
            throw new FuzzyDefinitionException($"{Label}: the range [{Format.Number(min)}, {Format.Number(max)}] is too wide to compute with; its width must stay below about 1e306.");
        }

        Min = min;
        Max = max;
    }
}
