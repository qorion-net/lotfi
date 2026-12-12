using System.Globalization;

namespace Lotfi.Tests.IO;

/// <summary>Assertions and helpers for the file-format tests.</summary>
internal static class ModelAssert
{
    /// <summary>The conformance models copied next to the test assembly (see the test project file).</summary>
    public static string ConformanceModels => Path.Combine(AppContext.BaseDirectory, "conformance", "models");

    /// <summary>
    /// Points per input: below the range, both ends, evenly spaced interior points, and above the range; the number of
    /// points per input shrinks with the number of inputs to keep the grid small.
    /// </summary>
    public static List<double[]> Grid(FuzzySystem system, bool outside = true)
    {
        var perInput = system.Inputs.Count switch { 1 => 41, 2 => 15, 3 => 8, _ => 5 };
        var axes = system.Inputs.Select(v =>
        {
            var span = v.Max - v.Min;
            var values = Enumerable.Range(0, perInput).Select(i => v.Min + (span * i / (perInput - 1))).ToList();
            values.Add(v.Min + (span * 0.123456789));
            if (outside)
            {
                values.Add(v.Min - (0.25 * span));
                values.Add(v.Max + (0.25 * span));
            }

            return values;
        }).ToList();

        var points = new List<double[]> { Array.Empty<double>() };
        foreach (var axis in axes)
        {
            points = points.SelectMany(p => axis.Select(x => p.Append(x).ToArray())).ToList();
        }

        return points;
    }

    /// <summary>Asserts that two systems give bit-identical outputs (or both throw) on <see cref="Grid"/>.</summary>
    public static void SameEvaluation(FuzzySystem expected, FuzzySystem actual, bool outside = true)
    {
        Assert.Equal(expected.Inputs.Names, actual.Inputs.Names);
        Assert.Equal(expected.Outputs.Names, actual.Outputs.Names);
        foreach (var point in Grid(expected, outside))
        {
            var (e, eError) = Evaluate(expected, point);
            var (a, aError) = Evaluate(actual, point);
            Assert.Equal(eError, aError);
            for (var o = 0; o < e.Length; o++)
            {
                if (!e[o].Equals(a[o]))
                {
                    Assert.Fail($"Output '{expected.Outputs[o].Name}' at ({string.Join(", ", point.Select(x => x.ToString("R", CultureInfo.InvariantCulture)))}): expected {e[o].ToString("R", CultureInfo.InvariantCulture)}, got {a[o].ToString("R", CultureInfo.InvariantCulture)}.");
                }
            }
        }
    }

    /// <summary>
    /// Asserts that the definitions match: kind, operators, variables, terms (type and parameters), rules and, unless
    /// <paramref name="displayNames"/> is false, the display names (.fll has no place for them).
    /// </summary>
    public static void SameDefinition(FuzzySystem expected, FuzzySystem actual, bool ruleText = true, bool displayNames = true)
    {
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.Kind, actual.Kind);
        Assert.Same(expected.Conjunction, actual.Conjunction);
        Assert.Same(expected.Disjunction, actual.Disjunction);
        Assert.Same(expected.Implication, actual.Implication);
        for (var i = 0; i < expected.Inputs.Count; i++)
        {
            var (e, a) = (expected.Inputs[i], actual.Inputs[i]);
            SameVariable(e, a, displayNames);
            Assert.Equal(e.OutOfRange, a.OutOfRange);
        }

        for (var o = 0; o < expected.Outputs.Count; o++)
        {
            var (e, a) = (expected.Outputs[o], actual.Outputs[o]);
            SameVariable(e, a, displayNames);
            Assert.Equal(e.DefaultValue, a.DefaultValue);
            Assert.Equal(e.ClampToRange, a.ClampToRange);
            Assert.Same(e.Aggregation, a.Aggregation);
            Assert.Equal(e.Defuzzifier, a.Defuzzifier);
        }

        Assert.Equal(expected.Rules.Count, actual.Rules.Count);
        for (var r = 0; r < expected.Rules.Count; r++)
        {
            Assert.Equal(expected.Rules[r].Weight, actual.Rules[r].Weight);
            if (ruleText)
            {
                Assert.Equal(expected.Rules[r].Text, actual.Rules[r].Text);
            }
        }
    }

    /// <summary>Runs <paramref name="action"/> under the Polish culture (decimal comma), restoring the culture afterwards.</summary>
    public static void UnderPolishCulture(Action action)
    {
        var (culture, uiCulture) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pl-PL");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("pl-PL");
            Assert.Equal("0,5", 0.5.ToString(CultureInfo.CurrentCulture));
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }

    /// <summary>Asserts a format error on the given line whose message contains every fragment.</summary>
    public static FuzzyFormatException Error(Func<object> read, int line, params string[] fragments)
    {
        var error = Assert.Throws<FuzzyFormatException>(read);
        Assert.Equal(line, error.Line);
        if (line > 0)
        {
            Assert.StartsWith($"Line {line}: ", error.Message, StringComparison.Ordinal);
        }

        foreach (var fragment in fragments)
        {
            Assert.Contains(fragment, error.Message, StringComparison.Ordinal);
        }

        return error;
    }

    private static void SameVariable(Variable expected, Variable actual, bool displayNames)
    {
        Assert.Equal(expected.Name, actual.Name);
        if (displayNames)
        {
            Assert.Equal(expected.DisplayName, actual.DisplayName);
        }

        Assert.Equal(expected.Min, actual.Min);
        Assert.Equal(expected.Max, actual.Max);
        Assert.Equal(expected.Terms.Names, actual.Terms.Names);
        for (var t = 0; t < expected.Terms.Count; t++)
        {
            if (displayNames)
            {
                Assert.Equal(expected.Terms[t].DisplayName, actual.Terms[t].DisplayName);
            }

            Assert.Equal(expected.Terms[t].Function.GetType(), actual.Terms[t].Function.GetType());
            Assert.Equal(expected.Terms[t].Function.Parameters, actual.Terms[t].Function.Parameters);
        }
    }

    private static (double[] Outputs, bool Threw) Evaluate(FuzzySystem system, double[] point)
    {
        var outputs = new double[system.Outputs.Count];
        try
        {
            system.Evaluate(point, outputs);
            return (outputs, false);
        }
        catch (ArgumentOutOfRangeException)
        {
            return (outputs, true);
        }
    }
}
