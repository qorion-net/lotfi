using System;
using System.Collections.Generic;
using System.Linq;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>
/// A membership function μ(x). The built-in functions live in <see cref="Lotfi.Membership"/>, follow the FuzzyLite 6
/// term definitions and parameter order exactly, and are immutable and thread-safe. Derive from this class (or use
/// <see cref="Custom(Func{double, double})"/>) for your own shapes.
/// </summary>
public abstract class MembershipFunction
{
    /// <summary>Initialises the function.</summary>
    protected MembershipFunction()
    {
    }

    /// <summary>Whether <see cref="ToPiecewiseLinear"/> returns the function exactly (Triangle, Trapezoid, Rectangle, …).</summary>
    public virtual bool IsPiecewiseLinear => false;

    /// <summary>Whether the function is strictly monotonic and therefore supports <see cref="Inverse"/> (Tsukamoto).</summary>
    public virtual bool IsMonotonic => false;

    /// <summary>The FuzzyLite class name, e.g. <c>"Triangle"</c> or <c>"Gaussian"</c>.</summary>
    public abstract string TypeName { get; }

    /// <summary>The parameters in FuzzyLite order, followed by the height when it is not 1.</summary>
    public abstract IReadOnlyList<double> Parameters { get; }

    /// <summary>The membership degree at <paramref name="x"/>.</summary>
    /// <param name="x">The point to evaluate.</param>
    /// <returns>The degree; NaN when <paramref name="x"/> is NaN.</returns>
    public abstract double Evaluate(double x);

    /// <summary>
    /// The function on <c>[min, max]</c> as a <see cref="PiecewiseLinear"/> set: exact when
    /// <see cref="IsPiecewiseLinear"/>; otherwise the interpolant through <paramref name="resolution"/> uniform
    /// segments plus the function's characteristic points (kinks, peaks, inflection points, shoulders).
    /// <see cref="Integration.Auto"/> does not use this method for smooth terms: it builds an adaptive interpolant.
    /// </summary>
    /// <param name="min">The lower end of the domain.</param>
    /// <param name="max">The upper end of the domain.</param>
    /// <param name="resolution">The number of uniform segments of an approximation (ignored when exact).</param>
    /// <returns>The piecewise-linear set, zero outside <c>[min, max]</c>.</returns>
    /// <exception cref="InvalidOperationException">The function returned a negative or non-finite degree.</exception>
    public virtual PiecewiseLinear ToPiecewiseLinear(double min, double max, int resolution)
    {
        Guard.Range(min, max, nameof(min), nameof(max));
        Guard.AtLeast(resolution, 1);
        var points = new List<double>(resolution + 8);
        for (var i = 0; i < resolution; i++)
        {
            points.Add(min + ((max - min) * i / resolution));
        }

        points.Add(max);
        var critical = new List<double>();
        AddCharacteristicPoints(critical);
        points.AddRange(critical.Where(c => c > min && c < max));
        points.Sort();
        var xs = points.Distinct().ToArray();
        var ys = new double[xs.Length];
        for (var i = 0; i < xs.Length; i++)
        {
            var y = Evaluate(xs[i]);
            if (!double.IsFinite(y) || y < 0)
            {
                throw new InvalidOperationException($"{this} returned {Format.Number(y)} at x = {Format.Number(xs[i])}; membership degrees must be finite and non-negative.");
            }

            ys[i] = y;
        }

        return new PiecewiseLinear(xs, ys, trusted: true);
    }

    /// <summary>
    /// The point where the function reaches <paramref name="degree"/> (Tsukamoto). The degree is limited to
    /// <c>[0, height]</c> and the result to <c>[min, max]</c>, so asymptotic shapes yield the range ends.
    /// </summary>
    /// <param name="degree">The activation degree.</param>
    /// <param name="min">The lower end of the output range.</param>
    /// <param name="max">The upper end of the output range.</param>
    /// <returns>The crisp value whose membership equals <paramref name="degree"/>.</returns>
    /// <exception cref="NotSupportedException">The function is not monotonic.</exception>
    public virtual double Inverse(double degree, double min, double max) =>
        throw new NotSupportedException($"{TypeName} is not monotonic and cannot be inverted; Tsukamoto outputs need monotonic terms (Ramp, Sigmoid, SShape, ZShape or Concave).");

    /// <summary>FuzzyLite-style description, e.g. <c>Triangle 0 5 10</c>.</summary>
    /// <returns>The type name followed by the parameters.</returns>
    public override string ToString()
    {
        var parameters = Parameters;
        return parameters.Count == 0 ? TypeName : TypeName + " " + string.Join(" ", parameters.Select(Format.Number));
    }

    /// <summary>
    /// Adds the points where an approximation should place a breakpoint: kinks, peaks, inflection points and shoulders
    /// (SPEC §2.4 lists them per class; user-defined functions have none). Points outside the domain are ignored.
    /// </summary>
    internal virtual void AddCharacteristicPoints(List<double> points)
    {
    }

    /// <summary>
    /// The read-only parameter list: <paramref name="parameters"/> followed by the height when it differs from 1
    /// (FuzzyLite convention). Built once per function.
    /// </summary>
    private protected static IReadOnlyList<double> WithHeight(double height, params double[] parameters) =>
        Array.AsReadOnly(height == 1.0 ? parameters : [.. parameters, height]);

    /// <summary>Limits an inverse to the output range.</summary>
    private protected static double ClampToRange(double x, double min, double max)
    {
        Guard.Range(min, max, nameof(min), nameof(max));
        return Math.Min(Math.Max(x, min), max);
    }

    /// <summary>Restricts breakpoints that continue constantly beyond both ends to <c>[min, max]</c>.</summary>
    private protected static PiecewiseLinear Restrict(double min, double max, ReadOnlySpan<double> xs, ReadOnlySpan<double> ys)
    {
        Guard.Range(min, max, nameof(min), nameof(max));
        var buffer = new PwlBuffer((3 * xs.Length) + 4);
        Pwl.Restrict(xs, ys, min, max, buffer);
        return buffer.ToPiecewiseLinear();
    }

    /// <summary>Triangle with vertices <c>a ≤ b ≤ c</c> (<c>a</c> may be −∞ and <c>c</c> may be +∞ for shoulders).</summary>
    /// <param name="a">The left vertex.</param>
    /// <param name="b">The top vertex.</param>
    /// <param name="c">The right vertex.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.Triangle Triangle(double a, double b, double c, double height = 1.0) => new(a, b, c, height);

    /// <summary>Trapezoid with vertices <c>a ≤ b ≤ c ≤ d</c> (open shoulders with ±∞).</summary>
    /// <param name="a">The bottom-left vertex.</param>
    /// <param name="b">The top-left vertex.</param>
    /// <param name="c">The top-right vertex.</param>
    /// <param name="d">The bottom-right vertex.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.Trapezoid Trapezoid(double a, double b, double c, double d, double height = 1.0) => new(a, b, c, d, height);

    /// <summary>Gaussian <c>h·exp(−(x − center)² / (2σ²))</c>.</summary>
    /// <param name="center">The mean.</param>
    /// <param name="sigma">The standard deviation (positive).</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.Gaussian Gaussian(double center, double sigma, double height = 1.0) => new(center, sigma, height);

    /// <summary>Two-sided Gaussian (MATLAB <c>gauss2mf</c>).</summary>
    /// <param name="center1">The mean of the left Gaussian.</param>
    /// <param name="sigma1">The standard deviation of the left Gaussian.</param>
    /// <param name="center2">The mean of the right Gaussian.</param>
    /// <param name="sigma2">The standard deviation of the right Gaussian.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.GaussianProduct GaussianProduct(double center1, double sigma1, double center2, double sigma2, double height = 1.0) =>
        new(center1, sigma1, center2, sigma2, height);

    /// <summary>Generalised bell <c>h / (1 + |(x − center) / width|^(2·slope))</c>.</summary>
    /// <param name="center">The centre.</param>
    /// <param name="width">The half width (non-zero).</param>
    /// <param name="slope">The slope.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.Bell Bell(double center, double width, double slope, double height = 1.0) => new(center, width, slope, height);

    /// <summary>Sigmoid <c>h / (1 + exp(−slope·(x − inflection)))</c>.</summary>
    /// <param name="inflection">The inflection point.</param>
    /// <param name="slope">The slope (negative for a decreasing sigmoid).</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.Sigmoid Sigmoid(double inflection, double slope, double height = 1.0) => new(inflection, slope, height);

    /// <summary>Absolute difference of two sigmoids.</summary>
    /// <param name="left">The inflection of the rising sigmoid.</param>
    /// <param name="rising">The slope of the rising sigmoid.</param>
    /// <param name="falling">The slope of the falling sigmoid.</param>
    /// <param name="right">The inflection of the falling sigmoid.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.SigmoidDifference SigmoidDifference(double left, double rising, double falling, double right, double height = 1.0) =>
        new(left, rising, falling, right, height);

    /// <summary>Product of two sigmoids.</summary>
    /// <param name="left">The inflection of the rising sigmoid.</param>
    /// <param name="rising">The slope of the rising sigmoid.</param>
    /// <param name="falling">The slope of the falling sigmoid.</param>
    /// <param name="right">The inflection of the falling sigmoid.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.SigmoidProduct SigmoidProduct(double left, double rising, double falling, double right, double height = 1.0) =>
        new(left, rising, falling, right, height);

    /// <summary>Z-shaped spline, decreasing from <paramref name="start"/> to <paramref name="end"/>.</summary>
    /// <param name="start">Where the descent starts.</param>
    /// <param name="end">Where the descent ends.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.ZShape ZShape(double start, double end, double height = 1.0) => new(start, end, height);

    /// <summary>S-shaped spline, increasing from <paramref name="start"/> to <paramref name="end"/>.</summary>
    /// <param name="start">Where the ascent starts.</param>
    /// <param name="end">Where the ascent ends.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.SShape SShape(double start, double end, double height = 1.0) => new(start, end, height);

    /// <summary>Pi-shaped spline: an S-shape times a Z-shape.</summary>
    /// <param name="bottomLeft">Where the ascent starts.</param>
    /// <param name="topLeft">Where the ascent ends.</param>
    /// <param name="topRight">Where the descent starts.</param>
    /// <param name="bottomRight">Where the descent ends.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.PiShape PiShape(double bottomLeft, double topLeft, double topRight, double bottomRight, double height = 1.0) =>
        new(bottomLeft, topLeft, topRight, bottomRight, height);

    /// <summary>Linear ramp from 0 at <paramref name="start"/> to the height at <paramref name="end"/> (decreasing when <c>end &lt; start</c>).</summary>
    /// <param name="start">Where the membership is 0.</param>
    /// <param name="end">Where the membership reaches the height.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.Ramp Ramp(double start, double end, double height = 1.0) => new(start, end, height);

    /// <summary>Rectangle: the height on the closed interval, 0 elsewhere.</summary>
    /// <param name="start">One end of the interval.</param>
    /// <param name="end">The other end of the interval.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.Rectangle Rectangle(double start, double end, double height = 1.0) => new(start, end, height);

    /// <summary>Raised cosine of the given width around <paramref name="center"/>.</summary>
    /// <param name="center">The centre.</param>
    /// <param name="width">The full width of the support (positive).</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.Cosine Cosine(double center, double width, double height = 1.0) => new(center, width, height);

    /// <summary>Concave curve reaching the height at <paramref name="end"/>.</summary>
    /// <param name="inflection">Where the membership is half the height.</param>
    /// <param name="end">Where the membership reaches the height.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.Concave Concave(double inflection, double end, double height = 1.0) => new(inflection, end, height);

    /// <summary>Spike <c>h·exp(−|10 (x − center) / width|)</c>.</summary>
    /// <param name="center">The centre.</param>
    /// <param name="width">The width (non-zero).</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.Spike Spike(double center, double width, double height = 1.0) => new(center, width, height);

    /// <summary>Step to the height at <paramref name="start"/>, towards <paramref name="direction"/> (typically ±∞).</summary>
    /// <param name="start">Where the step is.</param>
    /// <param name="direction">Any value right of <paramref name="start"/> for <c>x ≥ start</c>, left of it for <c>x ≤ start</c>.</param>
    /// <param name="height">The height (default 1).</param>
    /// <returns>The function.</returns>
    public static Membership.Binary Binary(double start, double direction, double height = 1.0) => new(start, direction, height);

    /// <summary>Linear interpolation between points, constant beyond the first and last point.</summary>
    /// <param name="points">The points in order of non-decreasing x.</param>
    /// <returns>The function.</returns>
    public static Membership.Discrete Discrete(params (double X, double Y)[] points) => new(points);

    /// <summary>A Sugeno constant consequent.</summary>
    /// <param name="value">The constant output value.</param>
    /// <returns>The function.</returns>
    public static Membership.Constant Constant(double value) => new(value);

    /// <summary>A Sugeno linear consequent <c>Σ cᵢ·inputᵢ + constant</c>.</summary>
    /// <param name="coefficients">One coefficient per input variable, in declared input order.</param>
    /// <param name="constant">The constant term.</param>
    /// <returns>The function.</returns>
    public static Membership.Linear Linear(ReadOnlySpan<double> coefficients, double constant) => new(coefficients, constant);

    /// <summary>A membership function defined by a delegate (approximated by the adaptive interpolant of <see cref="Integration.Auto"/>, from uniform seeds only).</summary>
    /// <param name="function">The function; it must be pure, thread-safe and return values ≥ 0.</param>
    /// <returns>The function.</returns>
    public static Membership.Custom Custom(Func<double, double> function) => new(function);
}
