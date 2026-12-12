using System.Collections;
using System.Globalization;
using Lotfi.Internal;
using Lotfi.Tests.Support;
using static Lotfi.RuleBuilder;

namespace Lotfi.Tests;

/// <summary>Convenience members of the public API: positional <c>params</c> evaluation, builder inspection, round-trip numbers.</summary>
public class ApiConvenienceTests
{
    /// <summary>A compile test of the whole <c>Evaluate</c> overload set: every form binds without ambiguity.</summary>
    [Fact]
    public void EvaluateOverloads_BindWithoutAmbiguity_AndAgree()
    {
        var system = Systems.Tipper();
        var expected = system.Evaluate(("service", 3.0), ("food", 8.0)).Value;
        double[] array = [3.0, 8.0];
        var outputs = new double[1];

        Assert.Equal(expected, system.Evaluate(3.0, 8.0).Value);
        Assert.Equal(expected, system.Evaluate(3, 8).Value);
        Assert.Equal(expected, system.Evaluate(array).Value);
        Assert.Equal(expected, system.Evaluate(new[] { 3.0, 8.0 }).Value);
        Assert.Equal(expected, system.Evaluate([3.0, 8.0]).Value);
        Assert.Equal(expected, system.Evaluate(array.AsSpan()).Value);
        Assert.Equal(expected, system.Evaluate((ReadOnlySpan<double>)array).Value);
        Assert.Equal(expected, system.Evaluate(inputs: array).Value);
        Assert.Equal(expected, system.Evaluate(new Dictionary<string, double> { ["service"] = 3, ["food"] = 8 }).Value);
        Assert.Equal(expected, system.Evaluate(("food", 8.0), ("service", 3.0)).Value);
        system.Evaluate(array, outputs);
        Assert.Equal(expected, outputs[0]);
        system.Evaluate(array.AsSpan(), outputs.AsSpan(), system.CreateWorkspace());
        Assert.Equal(expected, outputs[0]);

        Assert.Throws<ArgumentException>(() => system.Evaluate(3.0));
        Assert.Throws<ArgumentNullException>(() => system.Evaluate((double[])null!));
    }

    [Fact]
    public void Builder_ExposesWhatItHolds()
    {
        var builder = Systems.Rich().ToBuilder().Named("rich").And(TNorm.AlgebraicProduct);
        Assert.Equal("rich", builder.Name);
        Assert.Equal(SystemKind.Mamdani, builder.Kind);
        Assert.Same(TNorm.AlgebraicProduct, builder.Conjunction);
        Assert.Same(SNorm.Maximum, builder.Disjunction);
        Assert.Same(TNorm.Minimum, builder.ImplicationNorm);
        Assert.Same(SNorm.Maximum, builder.AggregationNorm);
        Assert.Equal(Defuzzifier.Centroid(), builder.DefaultDefuzzifier);
        Assert.Equal(["distance", "speed"], builder.Inputs.Select(v => v.Name));
        Assert.Equal(["brake", "steer"], builder.Outputs.Select(v => v.Name));
        Assert.Equal((0.0, 100.0), (builder.Inputs[0].Min, builder.Inputs[0].Max));
        Assert.Equal(["near", "medium", "far"], builder.Inputs[0].Terms.Select(t => t.Name));
        Assert.IsType<Lotfi.Membership.Triangle>(builder.Inputs[0].Terms[1].Function);
        Assert.Equal(7, builder.RuleTexts.Count);
        Assert.Equal("if distance is medium and speed is forward then brake is soft with 0.7", builder.RuleTexts[1]);

        // The views are live and read-only.
        var rules = builder.RuleTexts;
        builder.Rule(When(Is("distance", "far")).Then("brake", "none").WithWeight(0.5));
        Assert.Equal(8, rules.Count);
        Assert.Equal("if distance is far then brake is none with 0.5", rules[7]);
        builder.Input("speed", v => v.RemoveTerm("still"));
        Assert.Equal(["backward", "forward"], builder.Inputs[1].Terms.Select(t => t.Name));
        Assert.Throws<NotSupportedException>(() => ((IList<InputVariableBuilder>)builder.Inputs).Clear());
        Assert.False(builder.RuleTexts is IList);
        Assert.False(builder.Inputs[0].Terms is IList);
        Assert.Same(builder.Inputs, builder.Inputs);
        Assert.Same(builder.Inputs[0].Terms, builder.Inputs[0].Terms);
    }

    [Fact]
    public void RoundTripNumbers_FallBackToG17_WhenRDoesNotReadBack()
    {
        Assert.Equal("0.1", Format.Choose(0.1, "0.1"));
        Assert.Equal("0.10000000000000001", Format.Choose(0.1, "0.1000000000000001"));
        Assert.Equal("-0", Format.Choose(-0.0, "-0"));
        Assert.Equal("0", Format.Choose(0.0, "0"));
        Assert.Equal("-0", Format.Choose(-0.0, "0"));

        // On this runtime "R" round-trips, so the output is unchanged.
        var random = new Random(17);
        for (var i = 0; i < 10_000; i++)
        {
            var value = BitConverter.Int64BitsToDouble((long)(random.NextDouble() * long.MaxValue)) * (random.Next(2) == 0 ? 1 : -1);
            if (!double.IsFinite(value))
            {
                continue;
            }

            Assert.Equal(value.ToString("R", CultureInfo.InvariantCulture), Format.Number(value));
            Assert.Equal(value, double.Parse(Format.Number(value), CultureInfo.InvariantCulture));
        }
    }
}
