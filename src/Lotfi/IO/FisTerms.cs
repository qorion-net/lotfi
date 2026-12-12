using System;
using System.Linq;
using Lotfi.Membership;

namespace Lotfi.IO;

/// <summary>
/// The MATLAB membership functions and their mapping to Lotfi terms. MATLAB parameter vectors are ordered differently
/// from FuzzyLite's: <c>gaussmf [σ c]</c>, <c>gbellmf [a b c]</c> (width, slope, centre), <c>sigmf [a c]</c> (slope,
/// inflection), <c>dsigmf</c>/<c>psigmf [a1 c1 a2 c2]</c>, <c>gauss2mf [σ1 c1 σ2 c2]</c>.
/// </summary>
internal static class FisTerms
{
    public const string ConstantType = "constant";
    public const string LinearType = "linear";

    private static readonly (string Name, int Count)[] Types =
    [
        ("trimf", 3), ("trapmf", 4), ("gaussmf", 2), ("gauss2mf", 4), ("gbellmf", 3), ("sigmf", 2), ("dsigmf", 4),
        ("psigmf", 4), ("zmf", 2), ("smf", 2), ("pimf", 4), ("linzmf", 2), ("linsmf", 2), (ConstantType, 1), (LinearType, -1),
    ];

    /// <summary>The canonical (lower-case) name of a supported type, or <c>null</c>.</summary>
    public static string? Canonical(string type) =>
        Types.Select(t => t.Name).FirstOrDefault(name => string.Equals(name, type, StringComparison.OrdinalIgnoreCase));

    /// <summary>The supported type names, for messages.</summary>
    public static string Names => ModelText.Alternatives(Types.Select(t => t.Name));

    /// <summary>Creates the Lotfi term for a MATLAB membership function.</summary>
    /// <param name="type">A canonical type (see <see cref="Canonical"/>).</param>
    /// <param name="p">The MATLAB parameter vector.</param>
    /// <param name="inputCount">The number of inputs (a <c>linear</c> function has one coefficient per input plus a constant).</param>
    /// <param name="line">The line, for errors.</param>
    /// <param name="label">Describes the function in errors, e.g. <c>MF2 'warm'</c>.</param>
    /// <returns>The membership function.</returns>
    public static MembershipFunction Create(string type, double[] p, int inputCount, int line, string label)
    {
        var expected = type == LinearType ? inputCount + 1 : Types.First(t => t.Name == type).Count;
        if (p.Length != expected)
        {
            var what = type == LinearType ? $"{expected} parameters (one coefficient per input and a constant)" : $"{expected} parameter{(expected == 1 ? string.Empty : "s")}";
            throw ModelText.Error(line, $"{label}: {type} needs {what}, but has {p.Length}.");
        }

        if (p.Any(v => !double.IsFinite(v)))
        {
            throw ModelText.Error(line, $"{label}: {type} parameters must be finite numbers, but are [{string.Join(" ", p.Select(ModelText.Number))}].");
        }

        // MATLAB treats a ≥ b in these functions as a step at (a + b) / 2 that the FuzzyLite shapes do not reproduce.
        if (type is "smf" or "pimf" or "linzmf" or "linsmf" && !(p[0] < p[1]))
        {
            throw ModelText.Error(line, $"{label}: {type} needs its first parameter below the second ([{ModelText.Number(p[0])} {ModelText.Number(p[1])} ...]).");
        }

        if (type is "zmf" && !(p[0] <= p[1]))
        {
            throw ModelText.Error(line, $"{label}: zmf needs a ≤ b, but is [{ModelText.Number(p[0])} {ModelText.Number(p[1])}].");
        }

        try
        {
            return type switch
            {
                "trimf" => new Triangle(p[0], p[1], p[2]),
                "trapmf" => new Trapezoid(p[0], p[1], p[2], p[3]),
                "gaussmf" => new Gaussian(center: p[1], sigma: p[0]),
                "gauss2mf" => new GaussianProduct(center1: p[1], sigma1: p[0], center2: p[3], sigma2: p[2]),
                "gbellmf" => new Bell(center: p[2], width: p[0], slope: p[1]),
                "sigmf" => new Sigmoid(inflection: p[1], slope: p[0]),
                "dsigmf" => new SigmoidDifference(left: p[1], rising: p[0], falling: p[2], right: p[3]),
                "psigmf" => new SigmoidProduct(left: p[1], rising: p[0], falling: p[2], right: p[3]),
                "zmf" => new ZShape(p[0], p[1]),
                "smf" => new SShape(p[0], p[1]),
                "pimf" => new PiShape(p[0], p[1], p[2], p[3]),
                "linzmf" => new Ramp(start: p[1], end: p[0]),
                "linsmf" => new Ramp(start: p[0], end: p[1]),
                ConstantType => new Constant(p[0]),
                _ => new Linear(p.AsSpan(0, inputCount), p[inputCount]),
            };
        }
        catch (ArgumentException exception)
        {
            throw ModelText.Error(line, $"{label}: {type} [{string.Join(" ", p.Select(ModelText.Number))}] is invalid: {ModelText.Describe(exception)}", exception);
        }
    }

    /// <summary>The MATLAB type and parameter vector of a term.</summary>
    /// <param name="function">The membership function.</param>
    /// <param name="label">Describes the term in errors.</param>
    /// <returns>The MATLAB form.</returns>
    /// <exception cref="FuzzyFormatException">The function has no exact MATLAB equivalent.</exception>
    public static (string Type, double[] Parameters) ToMatlab(MembershipFunction function, string label)
    {
        var height = function switch
        {
            Triangle f => f.Height,
            Trapezoid f => f.Height,
            Gaussian f => f.Height,
            GaussianProduct f => f.Height,
            Bell f => f.Height,
            Sigmoid f => f.Height,
            SigmoidDifference f => f.Height,
            SigmoidProduct f => f.Height,
            ZShape f => f.Height,
            SShape f => f.Height,
            PiShape f => f.Height,
            Ramp f => f.Height,
            _ => 1.0,
        };
        if (height != 1.0)
        {
            throw ModelText.Error($"{label} ({function}) has height {ModelText.Number(height)}; MATLAB membership functions have no height, so it cannot be written to .fis.");
        }

        (string, double[])? result = function switch
        {
            Triangle f => ("trimf", [f.Left, f.Top, f.Right]),
            Trapezoid f => ("trapmf", [f.BottomLeft, f.TopLeft, f.TopRight, f.BottomRight]),
            Gaussian f => ("gaussmf", [f.Sigma, f.Center]),
            GaussianProduct f => ("gauss2mf", [f.Sigma1, f.Center1, f.Sigma2, f.Center2]),
            Bell f => ("gbellmf", [f.Width, f.Slope, f.Center]),
            Sigmoid f => ("sigmf", [f.Slope, f.Inflection]),
            SigmoidDifference f => ("dsigmf", [f.Rising, f.Left, f.Falling, f.Right]),
            SigmoidProduct f => ("psigmf", [f.Rising, f.Left, f.Falling, f.Right]),
            ZShape f => ("zmf", [f.Start, f.End]),
            SShape f when f.Start < f.End => ("smf", [f.Start, f.End]),
            PiShape f when f.BottomLeft < f.TopLeft => ("pimf", [f.BottomLeft, f.TopLeft, f.TopRight, f.BottomRight]),
            Ramp f when f.Start < f.End => ("linsmf", [f.Start, f.End]),
            Ramp f => ("linzmf", [f.End, f.Start]),
            Constant f => (ConstantType, [f.Value]),
            Linear f => (LinearType, [.. f.Coefficients, f.Intercept]),
            _ => null,
        };
        if (result is not { } matlab)
        {
            var reason = function is SShape or PiShape
                ? "an S-shaped step (start = end) behaves differently in MATLAB's smf/pimf"
                : $"{function.TypeName} has no MATLAB equivalent";
            throw ModelText.Error($"{label} ({function}) cannot be written to .fis: {reason}.");
        }

        if (matlab.Item2.Any(v => !double.IsFinite(v)))
        {
            throw ModelText.Error($"{label} ({function}) cannot be written to .fis: MATLAB membership functions need finite parameters (use finite shoulders inside the range).");
        }

        return matlab;
    }
}
