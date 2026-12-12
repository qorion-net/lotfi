using Lotfi.Membership;
using Lotfi.Tests.Support;

namespace Lotfi.Tests;

public class MembershipFunctionTests
{
    private const double Inf = double.PositiveInfinity;

    public static TheoryData<string, MembershipFunction, double, double> Values => new()
    {
        { "triangle rise", MembershipFunction.Triangle(0, 5, 10), 2.5, 0.5 },
        { "triangle top", MembershipFunction.Triangle(0, 5, 10), 5, 1 },
        { "triangle fall", MembershipFunction.Triangle(0, 5, 10), 7.5, 0.5 },
        { "triangle left of support", MembershipFunction.Triangle(0, 5, 10), -1, 0 },
        { "triangle right end", MembershipFunction.Triangle(0, 5, 10), 10, 0 },
        { "triangle height", MembershipFunction.Triangle(0, 5, 10, height: 0.5), 5, 0.5 },
        { "triangle jump at coincident vertices", MembershipFunction.Triangle(0, 0, 5), 0, 1 },
        { "triangle jump, left side", MembershipFunction.Triangle(0, 0, 5), -1e-9, 0 },
        { "triangle open left shoulder", MembershipFunction.Triangle(-Inf, 0, 5), -100, 1 },
        { "triangle open right shoulder", MembershipFunction.Triangle(0, 5, Inf), 1e6, 1 },
        { "triangle degenerate spike", MembershipFunction.Triangle(3, 3, 3), 3, 1 },
        { "triangle degenerate spike, off", MembershipFunction.Triangle(3, 3, 3), 3.0000001, 0 },
        { "trapezoid rise", MembershipFunction.Trapezoid(0, 2, 8, 10), 1, 0.5 },
        { "trapezoid plateau", MembershipFunction.Trapezoid(0, 2, 8, 10), 5, 1 },
        { "trapezoid fall", MembershipFunction.Trapezoid(0, 2, 8, 10), 9, 0.5 },
        { "trapezoid outside", MembershipFunction.Trapezoid(0, 2, 8, 10), 10.5, 0 },
        { "trapezoid infinite shoulder", MembershipFunction.Trapezoid(-Inf, -Inf, 1, 3), -50, 1 },
        { "trapezoid infinite shoulder slope", MembershipFunction.Trapezoid(-Inf, -Inf, 1, 3), 2, 0.5 },
        { "trapezoid only a infinite", MembershipFunction.Trapezoid(-Inf, 1, 2, 3), -7, 1 },
        { "trapezoid vertical edges", MembershipFunction.Trapezoid(1, 1, 2, 2), 1, 1 },
        { "rectangle closed left", MembershipFunction.Rectangle(2, 4), 2, 1 },
        { "rectangle closed right", MembershipFunction.Rectangle(2, 4), 4, 1 },
        { "rectangle outside", MembershipFunction.Rectangle(2, 4), 4.0001, 0 },
        { "rectangle reversed ends", MembershipFunction.Rectangle(4, 2, 0.3), 3, 0.3 },
        { "ramp up", MembershipFunction.Ramp(0, 10), 5, 0.5 },
        { "ramp up below", MembershipFunction.Ramp(0, 10), -1, 0 },
        { "ramp up above", MembershipFunction.Ramp(0, 10), 11, 1 },
        { "ramp down", MembershipFunction.Ramp(10, 0), 2.5, 0.75 },
        { "ramp down below", MembershipFunction.Ramp(10, 0), -1, 1 },
        { "binary right", MembershipFunction.Binary(5, Inf), 5, 1 },
        { "binary right, before", MembershipFunction.Binary(5, Inf), 4.99, 0 },
        { "binary left", MembershipFunction.Binary(5, -Inf), 5, 1 },
        { "binary left, after", MembershipFunction.Binary(5, -Inf), 5.01, 0 },
        { "gaussian one sigma", MembershipFunction.Gaussian(0, 1.5), 1.5, Math.Exp(-0.5) },
        { "gaussian height", MembershipFunction.Gaussian(2, 1, 0.5), 2, 0.5 },
        { "gaussian product plateau", MembershipFunction.GaussianProduct(2, 1, 5, 2), 3.5, 1 },
        { "gaussian product left", MembershipFunction.GaussianProduct(2, 1, 5, 2), 0, Math.Exp(-2) },
        { "gaussian product right", MembershipFunction.GaussianProduct(2, 1, 5, 2), 9, Math.Exp(-2) },
        { "bell half", MembershipFunction.Bell(0, 2, 3), 2, 0.5 },
        { "bell tail", MembershipFunction.Bell(0, 2, 3), 4, 1.0 / 65 },
        { "sigmoid inflection", MembershipFunction.Sigmoid(5, 2), 5, 0.5 },
        { "sigmoid value", MembershipFunction.Sigmoid(5, 2), 6, 1 / (1 + Math.Exp(-2)) },
        { "sigmoid difference", MembershipFunction.SigmoidDifference(2, 3, 3, 8), 5, Math.Abs((1 / (1 + Math.Exp(-9))) - (1 / (1 + Math.Exp(9)))) },
        { "sigmoid product", MembershipFunction.SigmoidProduct(2, 3, -3, 8), 5, 1 / (1 + Math.Exp(-9)) / (1 + Math.Exp(-9)) },
        { "zshape start", MembershipFunction.ZShape(0, 10), 0, 1 },
        { "zshape quarter", MembershipFunction.ZShape(0, 10), 2.5, 0.875 },
        { "zshape mid", MembershipFunction.ZShape(0, 10), 5, 0.5 },
        { "zshape three quarters", MembershipFunction.ZShape(0, 10), 7.5, 0.125 },
        { "zshape end", MembershipFunction.ZShape(0, 10), 10, 0 },
        { "sshape quarter", MembershipFunction.SShape(0, 10), 2.5, 0.125 },
        { "sshape mid", MembershipFunction.SShape(0, 10), 5, 0.5 },
        { "sshape three quarters", MembershipFunction.SShape(0, 10), 7.5, 0.875 },
        { "sshape step", MembershipFunction.SShape(3, 3), 3.1, 1 },
        { "pishape top", MembershipFunction.PiShape(0, 2, 6, 10), 4, 1 },
        { "pishape rise", MembershipFunction.PiShape(0, 2, 6, 10), 1, 0.5 },
        { "pishape fall", MembershipFunction.PiShape(0, 2, 6, 10), 8, 0.5 },
        { "cosine top", MembershipFunction.Cosine(5, 4), 5, 1 },
        { "cosine half", MembershipFunction.Cosine(5, 4), 4, 0.5 },
        { "cosine edge", MembershipFunction.Cosine(5, 4), 7, 0 },
        { "cosine outside", MembershipFunction.Cosine(5, 4), 8, 0 },
        { "concave increasing inflection", MembershipFunction.Concave(5, 10), 5, 0.5 },
        { "concave increasing", MembershipFunction.Concave(5, 10), 0, 1.0 / 3 },
        { "concave increasing end", MembershipFunction.Concave(5, 10), 12, 1 },
        { "concave decreasing inflection", MembershipFunction.Concave(10, 5), 10, 0.5 },
        { "concave decreasing end", MembershipFunction.Concave(10, 5), 2, 1 },
        { "spike top", MembershipFunction.Spike(5, 10), 5, 1 },
        { "spike tail", MembershipFunction.Spike(5, 10), 6, Math.Exp(-1) },
        { "discrete interpolation", MembershipFunction.Discrete((0, 0), (2, 1), (4, 0)), 1, 0.5 },
        { "discrete left constant", MembershipFunction.Discrete((0, 0.2), (2, 1)), -5, 0.2 },
        { "discrete right constant", MembershipFunction.Discrete((0, 0.2), (2, 1)), 5, 1 },
        { "discrete jump takes the larger value", MembershipFunction.Discrete((0, 0), (1, 0), (1, 1), (2, 1)), 1, 1 },
        { "discrete height", new Discrete([(0, 0), (2, 1), (4, 0)], 0.5), 2, 0.5 },
        { "constant", MembershipFunction.Constant(3), 123, 3 },
        { "custom", MembershipFunction.Custom(x => x / 10), 4, 0.4 },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void Evaluate_MatchesFuzzyLiteDefinition(string name, MembershipFunction function, double x, double expected)
    {
        Assert.False(string.IsNullOrEmpty(name));
        Assert.Equal(expected, function.Evaluate(x), 1e-15);
    }

    public static TheoryData<MembershipFunction> AllFunctions => new()
    {
        MembershipFunction.Triangle(0, 5, 10),
        MembershipFunction.Trapezoid(0, 2, 8, 10),
        MembershipFunction.Rectangle(2, 4),
        MembershipFunction.Ramp(0, 10),
        MembershipFunction.Binary(5, Inf),
        MembershipFunction.Gaussian(0, 1),
        MembershipFunction.GaussianProduct(2, 1, 5, 2),
        MembershipFunction.Bell(0, 2, 3),
        MembershipFunction.Sigmoid(5, 2),
        MembershipFunction.SigmoidDifference(2, 3, 3, 8),
        MembershipFunction.SigmoidProduct(2, 3, -3, 8),
        MembershipFunction.ZShape(0, 10),
        MembershipFunction.SShape(0, 10),
        MembershipFunction.PiShape(0, 2, 6, 10),
        MembershipFunction.Cosine(5, 4),
        MembershipFunction.Concave(5, 10),
        MembershipFunction.Spike(5, 10),
        MembershipFunction.Discrete((0, 0), (2, 1)),
        MembershipFunction.Constant(1),
        MembershipFunction.Custom(Math.Abs),
    };

    [Theory]
    [MemberData(nameof(AllFunctions))]
    public void Evaluate_NaNIn_NaNOut(MembershipFunction function) => Assert.True(double.IsNaN(function.Evaluate(double.NaN)));

    public static TheoryData<MembershipFunction, double, double> PiecewiseLinearFunctions => new()
    {
        { MembershipFunction.Triangle(0, 5, 10), -2, 12 },
        { MembershipFunction.Triangle(0, 0, 5), 0, 10 },
        { MembershipFunction.Triangle(0, 0, 5), -3, 10 },
        { MembershipFunction.Triangle(2, 7, 7, 0.6), 0, 10 },
        { MembershipFunction.Triangle(4, 4, 4), 0, 10 },
        { MembershipFunction.Triangle(-Inf, 3, 6), 0, 10 },
        { MembershipFunction.Triangle(1, 3, Inf), 0, 10 },
        { MembershipFunction.Triangle(-5, 3, 15), 0, 10 },
        { MembershipFunction.Trapezoid(0, 2, 8, 10), 0, 10 },
        { MembershipFunction.Trapezoid(-Inf, -Inf, 1, 3), 0, 10 },
        { MembershipFunction.Trapezoid(7, 9, Inf, Inf, 0.7), 0, 10 },
        { MembershipFunction.Trapezoid(3, 3, 3, 3), 0, 10 },
        { MembershipFunction.Trapezoid(1, 1, 4, 4), 0, 10 },
        { MembershipFunction.Rectangle(2, 4), 0, 10 },
        { MembershipFunction.Rectangle(0, 10), 0, 10 },
        { MembershipFunction.Rectangle(-3, 3), 0, 10 },
        { MembershipFunction.Ramp(2, 8), 0, 10 },
        { MembershipFunction.Ramp(8, 2), 0, 10 },
        { MembershipFunction.Ramp(20, 30), 0, 10 },
        { MembershipFunction.Binary(5, Inf), 0, 10 },
        { MembershipFunction.Binary(5, -Inf, 0.4), 0, 10 },
        { MembershipFunction.Binary(0, -Inf), 0, 10 },
        { MembershipFunction.Discrete((1, 0.1), (3, 0.9), (3, 0.2), (6, 0.5), (8, 0)), 0, 10 },
        { MembershipFunction.Discrete((5, 0.5)), 0, 10 },
    };

    [Theory]
    [MemberData(nameof(PiecewiseLinearFunctions))]
    public void ToPiecewiseLinear_IsExact(MembershipFunction function, double min, double max)
    {
        Assert.True(function.IsPiecewiseLinear);
        var pwl = function.ToPiecewiseLinear(min, max, resolution: 1);
        Assert.Equal(min, pwl.X[0]);
        Assert.Equal(max, pwl.X[pwl.Count - 1]);

        var random = new Random(42);
        for (var i = 0; i < 20_000; i++)
        {
            var x = min + ((max - min) * random.NextDouble());
            Assert.Equal(function.Evaluate(x), pwl.Evaluate(x), 1e-12);
        }

        // Every breakpoint and both domain ends, including the value at jumps.
        foreach (var x in function.Parameters.Where(double.IsFinite).Append(min).Append(max).Where(x => x >= min && x <= max))
        {
            Assert.Equal(function.Evaluate(x), pwl.Evaluate(x), 1e-12);
        }
    }

    public static TheoryData<MembershipFunction> SmoothFunctions => new()
    {
        MembershipFunction.Gaussian(3, 1.2),
        MembershipFunction.GaussianProduct(2, 1, 5, 2),
        MembershipFunction.Bell(5, 2, 2),
        MembershipFunction.Sigmoid(5, 2),
        MembershipFunction.SigmoidDifference(2, 3, 3, 8),
        MembershipFunction.SigmoidProduct(2, 3, -3, 8),
        MembershipFunction.ZShape(1, 9),
        MembershipFunction.SShape(1, 9),
        MembershipFunction.PiShape(0, 2, 6, 10),
        MembershipFunction.Cosine(5, 4),
        MembershipFunction.Concave(5, 10),
        MembershipFunction.Spike(4.321, 10),
        MembershipFunction.Custom(x => x * x / 100),
    };

    [Theory]
    [MemberData(nameof(SmoothFunctions))]
    public void ToPiecewiseLinear_ApproximatesSmoothFunctions(MembershipFunction function)
    {
        Assert.False(function.IsPiecewiseLinear);
        var pwl = function.ToPiecewiseLinear(0, 10, 1024);
        var random = new Random(7);
        for (var i = 0; i < 20_000; i++)
        {
            var x = 10 * random.NextDouble();
            Assert.Equal(function.Evaluate(x), pwl.Evaluate(x), 2e-4);
        }

        // Kinks and peaks are breakpoints, so the height of the set is reproduced.
        Assert.Equal(Reference.Max(function.Evaluate, 0, 10, 100_000), Enumerable.Range(0, pwl.Count).Max(i => pwl.Y[i]), 2e-4);
    }

    public static TheoryData<MembershipFunction> MonotonicFunctions => new()
    {
        MembershipFunction.Ramp(2, 8),
        MembershipFunction.Ramp(8, 2, 0.8),
        MembershipFunction.Sigmoid(5, 1.3),
        MembershipFunction.Sigmoid(5, -0.7, 0.9),
        MembershipFunction.SShape(1, 9),
        MembershipFunction.ZShape(1, 9, 0.6),
        MembershipFunction.Concave(5, 10),
        MembershipFunction.Concave(7, 4),
    };

    [Theory]
    [MemberData(nameof(MonotonicFunctions))]
    public void Inverse_RoundTrips(MembershipFunction function)
    {
        Assert.True(function.IsMonotonic);
        var height = function.Parameters.Count == 3 ? function.Parameters[2] : 1.0;
        for (var i = 1; i < 100; i++)
        {
            var degree = height * i / 100.0;
            var x = function.Inverse(degree, -1000, 1000);
            Assert.Equal(degree, function.Evaluate(x), 1e-9);
        }
    }

    [Fact]
    public void Inverse_IsClampedToTheRange()
    {
        Assert.Equal(10, MembershipFunction.Sigmoid(5, 1).Inverse(1, 0, 10));
        Assert.Equal(0, MembershipFunction.Sigmoid(5, 1).Inverse(0, 0, 10));
        Assert.Equal(10, MembershipFunction.Sigmoid(5, -1).Inverse(0, 0, 10));
        Assert.Equal(0, MembershipFunction.Concave(5, 10).Inverse(0, 0, 10));
        Assert.Equal(8, MembershipFunction.Ramp(2, 8, 0.5).Inverse(0.9, 0, 10));
    }

    [Fact]
    public void Inverse_NotSupportedForNonMonotonicFunctions()
    {
        Assert.False(MembershipFunction.Triangle(0, 5, 10).IsMonotonic);
        var exception = Assert.Throws<NotSupportedException>(() => MembershipFunction.Triangle(0, 5, 10).Inverse(0.5, 0, 10));
        Assert.Contains("Triangle", exception.Message, StringComparison.Ordinal);
        Assert.False(MembershipFunction.Sigmoid(5, 0).IsMonotonic);
        Assert.False(MembershipFunction.Concave(5, 5).IsMonotonic);
        Assert.False(MembershipFunction.Ramp(0, 1, 0).IsMonotonic);
    }

    [Fact]
    public void Parameters_FollowFuzzyLiteOrder_WithHeightOnlyWhenNotOne()
    {
        Assert.Equal([0.0, 5, 10], MembershipFunction.Triangle(0, 5, 10).Parameters);
        Assert.Equal([0.0, 5, 10, 0.5], MembershipFunction.Triangle(0, 5, 10, 0.5).Parameters);
        Assert.Equal([1.0, 2, 3, 4], MembershipFunction.GaussianProduct(1, 2, 3, 4).Parameters);
        Assert.Equal([1.0, 2, 3, 4], MembershipFunction.SigmoidDifference(1, 2, 3, 4).Parameters);
        Assert.Equal([0.0, 0.5, 2, 1, 0.8], new Discrete([(0, 0.5), (2, 1)], 0.8).Parameters);
        Assert.Equal([1.0, -2, 3], MembershipFunction.Linear([1, -2], 3).Parameters);
        Assert.Equal("Triangle", MembershipFunction.Triangle(0, 5, 10).TypeName);
        Assert.Equal("Trapezoid -inf -inf 1 3", MembershipFunction.Trapezoid(double.NegativeInfinity, double.NegativeInfinity, 1, 3).ToString());
        Assert.Equal("Gaussian 0.5 1.25 0.75", MembershipFunction.Gaussian(0.5, 1.25, 0.75).ToString());
    }

    [Fact]
    public void Linear_EvaluatesAgainstAllInputs()
    {
        var linear = MembershipFunction.Linear([2, -1], 0.5);
        Assert.Equal(2 * 3 - 4 + 0.5, linear.Evaluate([3.0, 4.0]));
        Assert.Throws<ArgumentException>(() => linear.Evaluate([3.0]));
        Assert.Throws<NotSupportedException>(() => linear.Evaluate(1.0));
    }

    public static TheoryData<Func<MembershipFunction>> InvalidFunctions => new()
    {
        () => MembershipFunction.Triangle(5, 3, 7),
        () => MembershipFunction.Triangle(0, double.NaN, 7),
        () => MembershipFunction.Triangle(0, 1, 2, -1),
        () => MembershipFunction.Trapezoid(0, 3, 2, 4),
        () => MembershipFunction.Trapezoid(double.NegativeInfinity, double.NegativeInfinity, Inf, Inf),
        () => MembershipFunction.Rectangle(0, Inf),
        () => MembershipFunction.Ramp(1, 1),
        () => MembershipFunction.Binary(1, 1),
        () => MembershipFunction.Gaussian(0, 0),
        () => MembershipFunction.GaussianProduct(0, 1, 2, -1),
        () => MembershipFunction.Bell(0, 0, 1),
        () => MembershipFunction.Cosine(0, -1),
        () => MembershipFunction.Spike(0, 0),
        () => MembershipFunction.SShape(5, 1),
        () => MembershipFunction.PiShape(0, 2, 8, 6),
        () => MembershipFunction.Discrete(),
        () => MembershipFunction.Discrete((2, 0), (1, 1)),
        () => MembershipFunction.Discrete((0, -0.1)),
        () => MembershipFunction.Constant(double.NaN),
        () => MembershipFunction.Linear([1, double.PositiveInfinity], 0),
    };

    [Theory]
    [MemberData(nameof(InvalidFunctions))]
    public void Constructor_RejectsInvalidParameters(Func<MembershipFunction> create) =>
        Assert.ThrowsAny<ArgumentException>(create);
}
