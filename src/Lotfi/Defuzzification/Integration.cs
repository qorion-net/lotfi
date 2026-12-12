using System;
using Lotfi.Internal;

namespace Lotfi;

/// <summary>How an integral defuzzifier represents and integrates the aggregated output set.</summary>
public enum IntegrationKind
{
    /// <summary>Exact when the output is exactly integrable; otherwise a fine piecewise-linear approximation.</summary>
    Auto = 0,

    /// <summary>Analytic integration of piecewise-linear sets; <see cref="FuzzySystemBuilder.Build"/> fails otherwise.</summary>
    Exact,

    /// <summary>FuzzyLite-compatible midpoint sampling.</summary>
    Midpoint,

    /// <summary>
    /// Riemann sums over evenly spaced points that include both ends of the range, as MATLAB's <c>evalfis</c> computes
    /// them.
    /// </summary>
    Riemann,

    /// <summary>scikit-fuzzy-compatible trapezoidal integration of the polygon through evenly spaced points.</summary>
    Trapezoid,
}

/// <summary>
/// How the aggregated output set of a Mamdani system is represented: exactly (the default whenever possible) or by
/// one of the sampling schemes used by other tools, for bit-level compatibility with them.
/// </summary>
public sealed class Integration : IEquatable<Integration>
{
    /// <summary>The smallest resolution of <see cref="Midpoint"/>, <see cref="Riemann"/> and <see cref="Trapezoid"/>.</summary>
    public const int MinResolution = 2;

    /// <summary>
    /// The largest resolution of <see cref="Midpoint"/>, <see cref="Riemann"/> and <see cref="Trapezoid"/>: the sampled
    /// pipelines tabulate every used term at that many points when the system is built.
    /// </summary>
    public const int MaxResolution = 1_000_000;

    /// <summary>The number of samples of the <c>Midpoint</c> fallback of <see cref="Auto"/> (operators without an exact form).</summary>
    internal const int AutoResolution = 1024;

    private Integration(IntegrationKind kind, int resolution)
    {
        Kind = kind;
        Resolution = resolution;
    }

    /// <summary>
    /// Exact integration when the output is exactly integrable. Otherwise every output term that is not
    /// piecewise-linear is replaced at <see cref="FuzzySystemBuilder.Build"/> by a deterministic adaptive interpolant
    /// (clip and intersection points stay exact, so the only error is the interpolation of the smooth curves), and
    /// operators without an exact form fall back to <c>Midpoint(1024)</c>.
    /// </summary>
    /// <remarks>
    /// The interpolant starts from 64 uniform segments plus the term's characteristic points (centres, inflection
    /// points, shoulders) and bisects every segment whose chord misses the term, at any of its three quarter points, by
    /// more than 2⁻¹⁸ ≈ 3.8·10⁻⁶ of the term's largest seed value; at most 4096 segments, none narrower than 2⁻⁴⁰ of the
    /// range. The tolerance is checked at those probe points, not everywhere: for smooth built-in terms the measured
    /// error stays within about 1.1 times the tolerance (typically 300–1400 segments), but a feature of a custom
    /// function narrower than the probe spacing can be missed, and a jump is only narrowed down to the minimum width.
    /// SPEC §2.4 specifies the procedure.
    /// </remarks>
    public static Integration Auto { get; } = new(IntegrationKind.Auto, AutoResolution);

    /// <summary>
    /// Analytic integration; <see cref="FuzzySystemBuilder.Build"/> throws unless every output term used by the rules
    /// is piecewise-linear, the implication is Minimum, AlgebraicProduct or BoundedDifference, and the aggregation is
    /// Maximum, BoundedSum or UnboundedSum.
    /// </summary>
    public static Integration Exact { get; } = new(IntegrationKind.Exact, 0);

    /// <summary>The scheme.</summary>
    public IntegrationKind Kind { get; }

    /// <summary>
    /// The number of samples or intervals of a sampling scheme; for <see cref="Auto"/> the resolution of its
    /// <c>Midpoint</c> fallback (1024; the adaptive interpolants do not use it); 0 for <see cref="Exact"/>.
    /// </summary>
    public int Resolution { get; }

    /// <summary>FuzzyLite-compatible sampling at <c>x_i = min + (i + 0.5)·dx</c>, <c>dx = (max − min) / n</c>, <c>i = 0..n−1</c>.</summary>
    /// <param name="resolution">The number of samples <c>n</c>, from <see cref="MinResolution"/> (2) to <see cref="MaxResolution"/> (1 000 000).</param>
    /// <returns>The integration scheme.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="resolution"/> is outside [2, 1 000 000].</exception>
    public static Integration Midpoint(int resolution) => new(IntegrationKind.Midpoint, CheckResolution(resolution));

    /// <summary>
    /// Sampling at <c>n</c> evenly spaced points including both ends, centroid <c>Σxμ / Σμ</c>, as MATLAB's
    /// <c>evalfis</c> computes it, with MATLAB's bisector and smallest/largest-of-maxima rules (verified against MATLAB
    /// R2026b with Fuzzy Logic Toolbox 26.2 and against GNU Octave's fuzzy-logic-toolkit 0.6.2).
    /// </summary>
    /// <param name="samples">The number of points <c>n</c>, from <see cref="MinResolution"/> (2) to <see cref="MaxResolution"/> (1 000 000).</param>
    /// <returns>The integration scheme.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="samples"/> is outside [2, 1 000 000].</exception>
    public static Integration Riemann(int samples) => new(IntegrationKind.Riemann, CheckResolution(samples));

    /// <summary>scikit-fuzzy-compatible integration of the polygon through <c>n</c> evenly spaced points including both ends.</summary>
    /// <param name="samples">The number of points <c>n</c>, from <see cref="MinResolution"/> (2) to <see cref="MaxResolution"/> (1 000 000).</param>
    /// <returns>The integration scheme.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="samples"/> is outside [2, 1 000 000].</exception>
    public static Integration Trapezoid(int samples) => new(IntegrationKind.Trapezoid, CheckResolution(samples));

    /// <summary>Whether a sampled scheme accepts <paramref name="resolution"/>.</summary>
    internal static bool IsValidResolution(double resolution) => resolution >= MinResolution && resolution <= MaxResolution && Math.Floor(resolution) == resolution;

    private static int CheckResolution(int resolution, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(resolution))] string? paramName = null) =>
        IsValidResolution(resolution)
            ? resolution
            : throw new ArgumentOutOfRangeException(paramName, resolution, $"'{paramName}' must be from {MinResolution} to {MaxResolution}, but was {resolution}.");

    /// <summary>Two integrations are equal when they have the same kind and resolution.</summary>
    /// <param name="other">The other integration.</param>
    /// <returns><c>true</c> when equal.</returns>
    public bool Equals(Integration? other) => other is not null && other.Kind == Kind && other.Resolution == Resolution;

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as Integration);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Kind, Resolution);

    /// <summary>For example <c>Auto</c>, <c>Exact</c> or <c>Midpoint(100)</c>.</summary>
    /// <returns>A readable description.</returns>
    public override string ToString() => Kind is IntegrationKind.Auto or IntegrationKind.Exact ? Kind.ToString() : $"{Kind}({Resolution})";
}
