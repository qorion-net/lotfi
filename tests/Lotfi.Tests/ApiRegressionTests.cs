using System.Collections;
using System.Reflection;
using Lotfi.IO;
using Lotfi.Membership;
using Lotfi.Tests.Support;
using static Lotfi.RuleBuilder;

namespace Lotfi.Tests;

/// <summary>Regression tests for the public API: −0 weights, read-only collections, NaN inputs in explanations.</summary>
public class ApiRegressionTests
{
    private static FuzzySystemBuilder Builder() =>
        FuzzySystem.Mamdani()
            .Input("x", 0, 10, v => v.Ramp("up", 0, 10).OutOfRange(OutOfRangePolicy.Throw))
            .Input("w", 0, 1, v => v.Ramp("up", 0, 1).OutOfRange(OutOfRangePolicy.Throw))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1).Triangle("u", 0.5, 1, 1));

    // ---------------------------------------------------------------------------------------------------------------
    // A weight of −0 is stored as +0, so the canonical text reads back.
    // ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void NegativeZeroWeight_IsNormalised_AndRoundTrips()
    {
        var typed = When(Is("x", "up")).Then("y", "t").WithWeight(-0.0);
        Assert.Equal(0, BitConverter.DoubleToInt64Bits(typed.Weight));
        var system = Builder().Rule(typed).Rule("if w is up then y is u").Build();
        Assert.Equal(0, BitConverter.DoubleToInt64Bits(system.Rules[0].Weight));
        Assert.Equal("if x is up then y is t with 0", system.Rules[0].Text);
        Assert.Equal(system.Rules[0].Text, Builder().Rule(system.Rules[0].Text).Build().Rules[0].Text);
        var read = FllFormat.Read(system.ToFll());
        Assert.Equal(system.Rules.Select(r => r.Text), read.Rules.Select(r => r.Text));
    }

    [Fact]
    public void NegativeZeroWeight_InAFisFile_IsNormalised()
    {
        var fis = Builder().Rule("if x is up then y is t").Build().ToFis().Replace("1 0, 1 (1) : 1", "1 0, 1 (-0) : 1", StringComparison.Ordinal);
        Assert.Contains("(-0)", fis, StringComparison.Ordinal);
        var system = FisFormat.Read(fis);
        Assert.Equal(0, BitConverter.DoubleToInt64Bits(system.Rules[0].Weight));
        Assert.Equal("if x is up then y is t with 0", system.Rules[0].Text);
        Assert.Equal(system.Rules[0].Text, FllFormat.Read(system.ToFll()).Rules[0].Text);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Immutable types expose read-only collections that cannot be cast back to arrays or lists.
    // ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Rules_CannotBeChangedThroughACast()
    {
        var system = Systems.Rich();
        var text = system.ToFll();
        var other = Systems.Tipper().Rules[0];
        Assert.Throws<NotSupportedException>(() => ((IList<Rule>)system.Rules)[0] = other);
        Assert.False(system.Rules is Rule[]);
        Assert.Throws<NotSupportedException>(() => ((IList<string>)system.Inputs.Names)[0] = "hacked");
        Assert.Throws<NotSupportedException>(() => ((IList<Consequent>)system.Rules[0].Consequents)[0] = new Consequent("steer", "left"));
        Assert.Equal(text, system.ToFll());
        Assert.Same(system.Rules, system.Rules);
        Assert.Same(system.Inputs.Names, system.Inputs.Names);
    }

    [Fact]
    public void ExplanationsAndExpressions_CannotBeChangedThroughACast()
    {
        var system = Systems.Rich();
        var explanation = system.Explain([30.0, 5.0]);
        var report = explanation.ToString();
        Assert.Throws<NotSupportedException>(() => ((IList<RuleExplanation>)explanation.Rules)[0] = explanation.Rules[1]);
        Assert.Throws<NotSupportedException>(() => ((IList<TermDegree>)explanation.Inputs[0].Degrees)[0] = default);
        Assert.Throws<NotSupportedException>(() => ((IList<TermDegree>)explanation.Outputs[0].Activations)[0] = default);
        Assert.Equal(report, explanation.ToString());

        var proposition = Is("x", "up").Very();
        Assert.Throws<NotSupportedException>(() => ((IList<Hedge>)proposition.Hedges)[0] = Hedge.Not);
        var typed = When(proposition).Then("y", "t");
        Assert.Throws<NotSupportedException>(() => ((IList<Consequent>)typed.Consequents)[0] = new Consequent("y", "u"));

        var linear = MembershipFunction.Linear([1.0, 2.0], 3);
        Assert.Throws<NotSupportedException>(() => ((IList<double>)linear.Coefficients)[0] = 5);
        Assert.Equal(1, linear.EvaluateUnchecked([1.0, 0.0]) - 3);
    }

    /// <summary>Every public collection-typed property of the public model is read-only and cached.</summary>
    [Fact]
    public void PublicCollections_AreReadOnlyAndCached()
    {
        var system = Systems.Rich();
        var explanation = system.Explain([30.0, 5.0]);
        var samples = new List<object>
        {
            system, system.Inputs, system.Outputs, system.Rules[0], system.Rules[3].Antecedent, explanation,
            explanation.Inputs[0], explanation.Rules[0], explanation.Outputs[0], When(Is("x", "up").Not()).Then("y", "t"),
            MembershipFunction.Linear([1.0, 2.0], 3), MembershipFunction.Constant(4), MembershipFunction.Custom(x => x),
            MembershipFunction.Discrete((0, 0), (1, 1)), MembershipFunction.Triangle(0, 1, 2, 0.5),
            MembershipFunction.Trapezoid(0, 1, 2, 3), MembershipFunction.Gaussian(0, 1), MembershipFunction.GaussianProduct(0, 1, 2, 1),
            MembershipFunction.Bell(0, 1, 2), MembershipFunction.Sigmoid(0, 1), MembershipFunction.SigmoidDifference(0, 1, 1, 2),
            MembershipFunction.SigmoidProduct(0, 1, 1, 2), MembershipFunction.ZShape(0, 1), MembershipFunction.SShape(0, 1),
            MembershipFunction.PiShape(0, 1, 2, 3), MembershipFunction.Ramp(0, 1), MembershipFunction.Rectangle(0, 1),
            MembershipFunction.Cosine(0, 1), MembershipFunction.Concave(0, 1), MembershipFunction.Spike(0, 1),
            MembershipFunction.Binary(0, double.PositiveInfinity),
        };
        samples.AddRange(system.Inputs);
        samples.AddRange(system.Outputs);
        samples.AddRange(system.Inputs[0].Terms);

        var checkedProperties = 0;
        foreach (var sample in samples)
        {
            foreach (var property in sample.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetIndexParameters().Length > 0 || !IsCollection(property.PropertyType))
                {
                    continue;
                }

                var value = property.GetValue(sample);
                checkedProperties++;
                Assert.True(value is not IList { IsReadOnly: false } || value is Array { Length: 0 }, $"{sample.GetType().Name}.{property.Name} is mutable ({value?.GetType().Name}).");
                Assert.True(ReferenceEquals(value, property.GetValue(sample)), $"{sample.GetType().Name}.{property.Name} allocates on every call.");
            }
        }

        Assert.True(checkedProperties > 30, $"only {checkedProperties} properties checked");
    }

    private static bool IsCollection(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() is var definition
            && (definition == typeof(IReadOnlyList<>) || definition == typeof(IReadOnlyCollection<>) || definition == typeof(IEnumerable<>)
                || definition == typeof(IList<>) || definition == typeof(ICollection<>));

    // ---------------------------------------------------------------------------------------------------------------
    // NaN inputs: checked first, as Evaluate does.
    // ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Explain_WithANaNInput_ReportsNaN_EvenWhenAnotherInputWouldThrow()
    {
        var system = Builder().Rule("if x is up and w is up then y is u").Build();
        var outputs = new double[1];
        system.Evaluate([double.NaN, 5], outputs);
        Assert.True(double.IsNaN(outputs[0]));

        var explanation = system.Explain([double.NaN, 5]);
        Assert.True(double.IsNaN(explanation.Result.Value));
        Assert.True(double.IsNaN(explanation.Outputs[0].Value));
        Assert.False(explanation.Outputs[0].IsDefault);
        Assert.Null(explanation.Outputs[0].AggregatedSet);
        Assert.Equal(5, explanation.Inputs[1].RawValue);
        Assert.True(double.IsNaN(explanation.Rules[0].Activation));
        Assert.All(explanation.Outputs[0].Activations, a => Assert.True(double.IsNaN(a.Degree)));
        Assert.Contains("y = nan", explanation.ToString(), StringComparison.Ordinal);

        // Without a NaN the policy still applies.
        Assert.Throws<ArgumentOutOfRangeException>(() => system.Explain([1.0, 5]));
        Assert.Throws<ArgumentOutOfRangeException>(() => system.Explain(("x", 1.0), ("w", 5.0)));
        Assert.True(double.IsNaN(system.Explain(("x", 1.0), ("w", double.NaN)).Result.Value));
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Discrete points are read-only too (the type is constructed from user data).
    // ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void DiscretePoints_AreReadOnly()
    {
        var discrete = new Discrete((0, 0), (1, 1));
        Assert.Throws<NotSupportedException>(() => ((IList<(double X, double Y)>)discrete.Points)[0] = (5, 5));
        Assert.Equal(0.5, discrete.Evaluate(0.5));
    }
}
