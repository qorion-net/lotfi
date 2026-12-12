using System;
using System.Collections.Generic;
using System.Linq;
using Lotfi.Membership;

namespace Lotfi.IO;

/// <summary>The FuzzyLite term types: names, parameter counts and construction (FuzzyLite 6 parameter order).</summary>
internal static class FllTerms
{
    public const string DiscreteType = "Discrete";
    public const string ConstantType = "Constant";
    public const string LinearType = "Linear";

    /// <summary>Term types with a fixed number of parameters followed by an optional height.</summary>
    private static readonly (string Name, int Count)[] Shapes =
    [
        ("Triangle", 3), ("Trapezoid", 4), ("Gaussian", 2), ("GaussianProduct", 4), ("Bell", 3), ("Sigmoid", 2),
        ("SigmoidDifference", 4), ("SigmoidProduct", 4), ("ZShape", 2), ("SShape", 2), ("PiShape", 4), ("Ramp", 2),
        ("Rectangle", 2), ("Cosine", 2), ("Concave", 2), ("Spike", 2), ("Binary", 2),
    ];

    /// <summary>Every supported type name.</summary>
    public static IEnumerable<string> Names => Shapes.Select(s => s.Name).Concat([DiscreteType, ConstantType, LinearType]);

    /// <summary>The canonical spelling of a supported type name (matched in any case), or <c>null</c>.</summary>
    public static string? Canonical(string type) =>
        Names.FirstOrDefault(name => string.Equals(name, type, StringComparison.OrdinalIgnoreCase));

    /// <summary>Why a known but unsupported FuzzyLite term type cannot be read, or <c>null</c> for other names.</summary>
    public static string? Unsupported(string type)
    {
        if (string.Equals(type, "Function", StringComparison.OrdinalIgnoreCase))
        {
            return "Function terms (formulas evaluated at run time) are not supported";
        }

        if (string.Equals(type, "Arc", StringComparison.OrdinalIgnoreCase) || string.Equals(type, "SemiEllipse", StringComparison.OrdinalIgnoreCase))
        {
            return $"the pyfuzzylite term type '{type}' is not supported";
        }

        return null;
    }

    /// <summary>Creates a term from its FuzzyLite parameters.</summary>
    /// <param name="type">A canonical type name (see <see cref="Canonical"/>).</param>
    /// <param name="p">The parameters as written.</param>
    /// <param name="inputCount">The number of input variables (for <c>Linear</c>).</param>
    /// <param name="line">The line, for errors.</param>
    /// <param name="term">The term name, for errors.</param>
    /// <returns>The membership function.</returns>
    public static MembershipFunction Create(string type, double[] p, int inputCount, int line, string term)
    {
        FuzzyFormatException CountError(string expected) =>
            ModelText.Error(line, $"term '{term}': {type} needs {expected}, but has {p.Length} parameter(s).");

        int count;
        switch (type)
        {
            case ConstantType:
                count = 1;
                if (p.Length != 1)
                {
                    throw CountError("1 parameter (the value)");
                }

                break;
            case LinearType:
                count = inputCount;
                if (p.Length < inputCount || p.Length > inputCount + 1)
                {
                    throw CountError($"one coefficient per input variable ({inputCount}) and an optional constant");
                }

                break;
            case DiscreteType:
                count = 2 * (p.Length / 2);
                if (p.Length < 2)
                {
                    throw CountError("at least one x y pair and an optional height");
                }

                break;
            default:
                count = Shapes.First(s => s.Name == type).Count;
                if (p.Length < count || p.Length > count + 1)
                {
                    throw CountError($"{count} parameters and an optional height");
                }

                break;
        }

        try
        {
            return Construct(type, p, count);
        }
        catch (ArgumentException exception)
        {
            throw ModelText.Error(line, $"term '{term}' ({type}): {ModelText.Describe(exception)}", exception);
        }
    }

    /// <summary>Whether <see cref="FllWriter"/> can write the function (every built-in type except <see cref="Custom"/>).</summary>
    /// <param name="function">The membership function.</param>
    /// <returns><c>true</c> for the FuzzyLite term types.</returns>
    public static bool IsWritable(MembershipFunction function) =>
        function is Triangle or Trapezoid or Gaussian or GaussianProduct or Bell or Sigmoid or SigmoidDifference
            or SigmoidProduct or ZShape or SShape or PiShape or Ramp or Rectangle or Cosine or Concave or Spike or Binary
            or Discrete or Constant or Linear;

    /// <summary>Builds the term; <paramref name="count"/> parameters are shape parameters, an extra one is the height.</summary>
    private static MembershipFunction Construct(string type, double[] p, int count)
    {
        var h = p.Length > count ? p[count] : 1.0;
        return type switch
        {
            ConstantType => new Constant(p[0]),
            LinearType => new Linear(p.AsSpan(0, count), p.Length > count ? p[count] : 0.0),
            DiscreteType => new Discrete(Enumerable.Range(0, count / 2).Select(i => (p[2 * i], p[(2 * i) + 1])), h),
            "Triangle" => new Triangle(p[0], p[1], p[2], h),
            "Trapezoid" => new Trapezoid(p[0], p[1], p[2], p[3], h),
            "Gaussian" => new Gaussian(p[0], p[1], h),
            "GaussianProduct" => new GaussianProduct(p[0], p[1], p[2], p[3], h),
            "Bell" => new Bell(p[0], p[1], p[2], h),
            "Sigmoid" => new Sigmoid(p[0], p[1], h),
            "SigmoidDifference" => new SigmoidDifference(p[0], p[1], p[2], p[3], h),
            "SigmoidProduct" => new SigmoidProduct(p[0], p[1], p[2], p[3], h),
            "ZShape" => new ZShape(p[0], p[1], h),
            "SShape" => new SShape(p[0], p[1], h),
            "PiShape" => new PiShape(p[0], p[1], p[2], p[3], h),
            "Ramp" => new Ramp(p[0], p[1], h),
            "Rectangle" => new Rectangle(p[0], p[1], h),
            "Cosine" => new Cosine(p[0], p[1], h),
            "Concave" => new Concave(p[0], p[1], h),
            "Spike" => new Spike(p[0], p[1], h),
            _ => new Binary(p[0], p[1], h),
        };
    }
}
