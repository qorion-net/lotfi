using Lotfi.Tests.Support;

namespace Lotfi.Tests;

public class SystemApiTests
{
    [Fact]
    public void Model_IsExposedForTooling()
    {
        var system = Systems.Tipper();
        Assert.Equal(SystemKind.Mamdani, system.Kind);
        Assert.Equal(["service", "food"], system.Inputs.Names);
        Assert.Equal(1, system.Inputs.IndexOf("food"));
        Assert.True(system.Inputs.TryGet("service", out var service));
        Assert.Equal(0, service.Index);
        Assert.Equal(10, service.Max);
        Assert.Equal(OutOfRangePolicy.Clamp, service.OutOfRange);
        Assert.Equal(2, service.Terms["excellent"].Index);
        Assert.IsType<Lotfi.Membership.Gaussian>(service.Terms[0].Function);
        Assert.Equal(Math.Exp(-0.5), service.Terms["poor"].Membership(1.5), 1e-15);
        Assert.Equal(3, system.Rules.Count);
        Assert.Same(TNorm.Minimum, system.Conjunction);
        Assert.Same(SNorm.Maximum, system.Disjunction);
        Assert.Same(TNorm.Minimum, system.Implication);
        Assert.Equal(15, system.Outputs["tip"].DefaultValue);
        Assert.Equal(Defuzzifier.Centroid(Integration.Auto), system.Outputs["tip"].Defuzzifier);

        var degrees = service.Fuzzify(20);
        Assert.Equal(service.Terms.Select(t => t.Membership(10)), degrees);

        var unknown = Assert.Throws<ArgumentException>(() => system.Inputs["servise"]);
        Assert.Contains("There is no input variable named 'servise'. Did you mean 'service'?", unknown.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => service.Terms["god"]);
    }

    [Fact]
    public void NaNInput_MakesEveryOutputNaN()
    {
        var system = Systems.Rich();
        var outputs = new double[2];
        system.Evaluate([double.NaN, 1], outputs);
        Assert.All(outputs, o => Assert.True(double.IsNaN(o)));
        Assert.True(double.IsNaN(system.Explain([1.0, double.NaN]).Result["brake"]));
    }

    [Fact]
    public void OutOfRangePolicies()
    {
        FuzzySystem Build(OutOfRangePolicy policy) => FuzzySystem.Mamdani()
            .Input("x", 0, 10, v => v.Ramp("high", 5, 15).OutOfRange(policy))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.2, 0.4).Triangle("u", 0.6, 0.8, 1))
            .Rules("""
                if x is high then y is u
                if x is not high then y is t
                """)
            .Build();

        var clamp = Build(OutOfRangePolicy.Clamp);
        Assert.Equal(clamp.Evaluate([10.0]).Value, clamp.Evaluate([14.0]).Value);
        var allow = Build(OutOfRangePolicy.Allow);
        Assert.NotEqual(allow.Evaluate([10.0]).Value, allow.Evaluate([14.0]).Value);
        Assert.Equal(14, allow.Explain([14.0]).Inputs[0].Value);
        Assert.Equal(10, clamp.Explain([14.0]).Inputs[0].Value);
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => Build(OutOfRangePolicy.Throw).Evaluate([14.0]));
        Assert.Contains("Input 'x' is 14, outside its range [0, 10]", exception.Message, StringComparison.Ordinal);
        Assert.Equal("inputs", exception.ParamName);
    }

    [Fact]
    public void ArgumentErrors_AreSpecific()
    {
        var system = Systems.Tipper();
        var length = Assert.Throws<ArgumentException>(() => system.Evaluate([1.0]));
        Assert.Contains("Expected 2 input value(s) in declared order (service, food), but got 1", length.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => system.Evaluate([1.0, 2.0], Span<double>.Empty));
        var unknown = Assert.Throws<ArgumentException>(() => system.Evaluate(("servce", 1.0), ("food", 2.0)));
        Assert.Contains("Unknown input 'servce'. Did you mean 'service'?", unknown.Message, StringComparison.Ordinal);
        var output = Assert.Throws<ArgumentException>(() => system.Evaluate(("tip", 1.0)));
        Assert.Contains("'tip' is an output variable", output.Message, StringComparison.Ordinal);
        var missing = Assert.Throws<ArgumentException>(() => system.Evaluate(("service", 1.0)));
        Assert.Contains("Missing value for input(s) 'food'", missing.Message, StringComparison.Ordinal);
        var twice = Assert.Throws<ArgumentException>(() => system.Evaluate(("service", 1.0), ("service", 2.0), ("food", 1.0)));
        Assert.Contains("given more than once", twice.Message, StringComparison.Ordinal);
        var foreign = Assert.Throws<ArgumentException>(() => system.Evaluate([1.0, 2.0], new double[1], Systems.Tipper().CreateWorkspace()));
        Assert.Contains("different FuzzySystem", foreign.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FuzzyResult_Accessors()
    {
        var result = Systems.Rich().Evaluate([30.0, 5.0]);
        Assert.Equal(2, result.Count);
        Assert.Equal(result[0], result["brake"]);
        Assert.Equal(result[1], result["steer"]);
        Assert.True(result.TryGetValue("steer", out var steer));
        Assert.Equal(result[1], steer);
        Assert.False(result.TryGetValue("speed", out _));
        Assert.Throws<InvalidOperationException>(() => result.Value);
        var unknown = Assert.Throws<ArgumentException>(() => result["brak"]);
        Assert.Contains("Did you mean 'brake'?", unknown.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => result[2]);
        Assert.Equal(["brake", "steer"], result.Select(p => p.Name));
        Assert.StartsWith("brake = ", result.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, default(FuzzyResult).Count);
    }

    [Fact]
    public void Explain_RecordsEveryStep()
    {
        var system = Systems.Rich();
        double[] inputs = [30.0, 5.0];
        var explanation = system.Explain(inputs);
        Assert.Equal(system.Evaluate(inputs), explanation.Result);
        Assert.Equal(Reference.Activations(system, inputs), explanation.Rules.Select(r => r.Activation), new ToleranceComparer(1e-15));
        Assert.Equal(system.Inputs["distance"].Terms.Select(t => t.Membership(30)), explanation.Inputs[0].Degrees.Select(d => d.Degree));
        Assert.Equal(0.7, explanation.Rules[1].Weight);

        var brake = explanation.Outputs[0];
        Assert.False(brake.IsDefault);
        Assert.NotNull(brake.AggregatedSet);
        Assert.Equal(brake.Value, brake.AggregatedSet!.Centroid(), 1e-12);
        Assert.Equal(explanation.Rules[0].Activation, brake.Activations.Single(a => a.Term.Name == "hard").Degree);

        var report = explanation.ToString();
        Assert.Contains("distance = 30", report, StringComparison.Ordinal);
        Assert.Contains("if distance is medium and speed is forward then brake is soft with 0.7", report, StringComparison.Ordinal);
        Assert.Contains("aggregated set:", report, StringComparison.Ordinal);

        var sampled = Systems.Tipper(Integration.Midpoint(200)).Explain(("service", 3.0), ("food", 8.0));
        Assert.Equal(200, sampled.Outputs[0].AggregatedSet!.Count);

        var none = FuzzySystem.Mamdani()
            .Input("x", 0, 10, v => v.Triangle("mid", 4, 5, 6))
            .Output("y", 0, 30, v => v.Triangle("t", 0, 5, 10))
            .Rule("if x is mid then y is t")
            .Build()
            .Explain([1.0]);
        Assert.True(none.Outputs[0].IsDefault);
        Assert.Null(none.Outputs[0].AggregatedSet);
    }

    [Fact]
    public void ToBuilder_CopiesTheDefinition_AndLeavesTheSystemUnchanged()
    {
        var original = Systems.Rich();
        var copy = original.ToBuilder().Build();
        var random = new Random(11);
        for (var i = 0; i < 50; i++)
        {
            double[] inputs = [100 * random.NextDouble(), (20 * random.NextDouble()) - 10];
            Assert.Equal(original.Evaluate(inputs).Values.ToArray(), copy.Evaluate(inputs).Values.ToArray());
        }

        var before = original.Evaluate([30.0, 5.0]).Values.ToArray();
        var tuned = original.ToBuilder()
            .Output("brake", v => v.RemoveTerm("soft").Triangle("soft", 0.3, 0.6, 0.9))
            .Input("distance", v => v.Range(0, 200))
            .Build();
        Assert.Equal(200, tuned.Inputs["distance"].Max);
        Assert.NotEqual(before, tuned.Evaluate([30.0, 5.0]).Values.ToArray());
        Assert.Equal(before, original.Evaluate([30.0, 5.0]).Values.ToArray());
        Assert.Equal(original.Rules.Select(r => r.Text), tuned.Rules.Select(r => r.Text));
    }

    [Fact]
    public void Build_ValidatesTheModel()
    {
        static string Error(Func<FuzzySystem> build) => Assert.Throws<FuzzyDefinitionException>(build).Message;

        Assert.Equal("The system has no input variables; add one with Input(name, min, max, configure).", Error(() => FuzzySystem.Mamdani().Build()));
        Assert.StartsWith("The system has no output variables", Error(() => FuzzySystem.Mamdani().Input("x", 0, 1, v => v.Ramp("r", 0, 1)).Build()), StringComparison.Ordinal);
        Assert.StartsWith("The system has no rules", Error(() => FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.Ramp("r", 0, 1))
            .Output("y", 0, 1, v => v.Ramp("r", 0, 1))
            .Build()), StringComparison.Ordinal);

        Assert.Equal(
            "Input 'service', term 'poor': Triangle requires a ≤ b ≤ c with a finite top vertex b, but got a = 5, b = 3, c = 7.",
            Error(() => FuzzySystem.Mamdani().Input("service", 0, 10, v => v.Triangle("poor", 5, 3, 7)).Build()));
        Assert.Equal(
            "Output 'tip', term 'g': Gaussian requires a finite, positive sigma, but got 0.",
            Error(() => FuzzySystem.Mamdani().Output("tip", 0, 30, v => v.Gaussian("g", 15, 0)).Build()));
        Assert.Equal(
            "Input 'x': the range must be finite with min < max, but is [5, 5].",
            Error(() => FuzzySystem.Mamdani().Input("x", 5, 5, v => { }).Build()));
        Assert.Equal(
            "Input 'x' already has a term named 'a'.",
            Error(() => FuzzySystem.Mamdani().Input("x", 0, 1, v => v.Ramp("a", 0, 1).Ramp("a", 1, 0)).Build()));
        Assert.Equal(
            "Output 'x': a variable with this name already exists (names must be unique across inputs and outputs).",
            Error(() => FuzzySystem.Mamdani().Input("x", 0, 1, v => { }).Output("x", 0, 1, v => { }).Build()));
        Assert.StartsWith("There is no input variable named 'y'.", Error(() => FuzzySystem.Mamdani().Input("x", 0, 1, v => { }).Input("y", v => { }).Build()), StringComparison.Ordinal);
        Assert.Contains("Input 'x', term 'c': Constant terms are Sugeno consequents",
            Error(() => FuzzySystem.Sugeno().Input("x", 0, 1, v => v.Term("c", MembershipFunction.Constant(1))).Output("y", 0, 1, v => v.Constant("c", 1)).Rule("if x is c then y is c").Build()),
            StringComparison.Ordinal);
        Assert.Contains("returned -1 at x = 0",
            Error(() => FuzzySystem.Mamdani().Input("x", 0, 1, v => v.Ramp("r", 0, 1)).Output("y", 0, 1, v => v.Custom("bad", _ => -1)).Rule("if x is r then y is bad").Build()),
            StringComparison.Ordinal);
    }

    private sealed class ToleranceComparer(double tolerance) : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) <= tolerance;

        public int GetHashCode(double obj) => 0;
    }
}
