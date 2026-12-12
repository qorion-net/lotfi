using Lotfi.IO;
using Lotfi.Tests.Support;

namespace Lotfi.Tests.IO;

/// <summary>For every model, reading what was written evaluates identically (bit for bit) on a grid of inputs.</summary>
public class RoundTripTests
{
    /// <summary>Models by name, with the reason they cannot be written to .fis (<c>null</c> when they can).</summary>
    private static readonly Dictionary<string, (Func<FuzzySystem> Create, string? NotFis)> Catalogue = new()
    {
        ["tipper-auto"] = (() => Systems.Tipper(), null),
        ["tipper-exact"] = (() => Systems.Tipper(Integration.Exact), null),
        ["tipper-midpoint"] = (() => Systems.Tipper(Integration.Midpoint(100)), null),
        ["tipper-riemann-101"] = (() => Systems.Tipper(Integration.Riemann(101)), null),
        ["tipper-riemann-51"] = (() => Systems.Tipper(Integration.Riemann(51)), null),
        ["tipper-trapezoid"] = (() => Systems.Tipper(Integration.Trapezoid(201)), null),
        ["rich"] = (() => Systems.Rich(), "cannot be written to .fis"),
        ["rich-sampled"] = (() => Systems.Rich(TNorm.AlgebraicProduct, SNorm.AlgebraicSum, Defuzzifier.Bisector(Integration.Midpoint(300))), "cannot be written to .fis"),
        ["fuzzylite-terms"] = (FuzzyLiteTerms, "cannot be written to .fis"),
        ["matlab-terms"] = (MatlabTerms, null),
        ["sugeno"] = (Sugeno, null),
        ["sugeno-mixed-defuzzifiers"] = (SugenoMixedDefuzzifiers, "use different aggregations or defuzzifiers"),
        ["tsukamoto"] = (Tsukamoto, "Tsukamoto systems cannot be written to .fis"),
        ["policies"] = (Policies, null),
        ["per-output-settings"] = (PerOutputSettings, "use different aggregations or defuzzifiers"),
        ["operators-1"] = (() => Operators(TNorm.AlgebraicProduct, SNorm.AlgebraicSum, TNorm.BoundedDifference, SNorm.BoundedSum), null),
        ["operators-2"] = (() => Operators(TNorm.DrasticProduct, SNorm.DrasticSum, TNorm.EinsteinProduct, SNorm.EinsteinSum), null),
        ["operators-3"] = (() => Operators(TNorm.HamacherProduct, SNorm.HamacherSum, TNorm.NilpotentMinimum, SNorm.NilpotentMaximum), null),
        ["operators-4"] = (() => Operators(TNorm.Minimum, SNorm.NormalizedSum, TNorm.AlgebraicProduct, SNorm.UnboundedSum), null),
        ["defuzzifiers"] = (Defuzzifiers, "use different aggregations or defuzzifiers"),
    };

    public static TheoryData<string> Models() => new(Catalogue.Keys);

    [Theory]
    [MemberData(nameof(Models))]
    public void Fll_round_trip_evaluates_identically(string model)
    {
        var system = Catalogue[model].Create();
        var text = FllFormat.Write(system);
        var read = FllFormat.Read(text);

        ModelAssert.SameDefinition(system, read);
        ModelAssert.SameEvaluation(system, read);
        Assert.Equal(text, FllFormat.Write(read));
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void Fis_round_trip_evaluates_identically_or_names_the_obstacle(string model)
    {
        var (create, notFis) = Catalogue[model];
        var system = create();
        if (notFis is not null)
        {
            var error = Assert.Throws<FuzzyFormatException>(() => FisFormat.Write(system));
            Assert.Contains(notFis, error.Message, StringComparison.Ordinal);
            return;
        }

        var text = FisFormat.Write(system);
        var read = FisFormat.Read(text);
        ModelAssert.SameDefinition(system, read);
        ModelAssert.SameEvaluation(system, read);
        Assert.Equal(text, FisFormat.Write(read));

        // And through the other format: .fis -> .fll -> .fis keeps the same evaluation.
        var viaFll = FllFormat.Read(FllFormat.Write(read));
        ModelAssert.SameEvaluation(system, viaFll);
        Assert.Equal(text, FisFormat.Write(viaFll));
    }

    [Fact]
    public void Imported_models_can_switch_to_exact_integration()
    {
        var sampled = FllFormat.Read(FllFormat.Write(Systems.Tipper(Integration.Midpoint(100))));
        var exact = FllFormat.Read(FllFormat.Write(Systems.Tipper(Integration.Midpoint(100))), new FllReadOptions { Integration = Integration.Auto });
        ModelAssert.SameEvaluation(Systems.Tipper(), exact);
        Assert.NotEqual(sampled.Evaluate(("service", 3.0), ("food", 8.0)).Value, exact.Evaluate(("service", 3.0), ("food", 8.0)).Value);
    }

    [Fact]
    public void Round_trips_under_a_culture_with_a_decimal_comma() =>
        ModelAssert.UnderPolishCulture(() =>
        {
            foreach (var model in new[] { "rich", "matlab-terms", "sugeno", "policies" })
            {
                var system = Catalogue[model].Create();
                ModelAssert.SameEvaluation(system, FllFormat.Read(FllFormat.Write(system)));
                if (Catalogue[model].NotFis is null)
                {
                    ModelAssert.SameEvaluation(system, FisFormat.Read(FisFormat.Write(system)));
                }
            }
        });

    /// <summary>Every FuzzyLite term type, with heights and infinite shoulders, on inputs and outputs.</summary>
    private static FuzzySystem FuzzyLiteTerms() =>
        FuzzySystem.Mamdani()
            .Named("all FuzzyLite terms")
            .Input("x", 0, 10, v => v
                .Triangle("triangle", double.NegativeInfinity, 2, 5, height: 0.9)
                .Trapezoid("trapezoid", 4, 6, double.PositiveInfinity, double.PositiveInfinity)
                .Gaussian("gaussian", 5, 1.3, height: 0.7)
                .GaussianProduct("gaussprod", 3, 1, 6, 1.5)
                .Bell("bell", 5, 1.2, 3)
                .Sigmoid("sigmoid", 5, -1.5)
                .SigmoidDifference("sigdiff", 2, 3, -3, 8)
                .SigmoidProduct("sigprod", 2, 3, -3, 8, height: 0.5))
            .Input("w", -1, 1, v => v
                .ZShape("zshape", -0.5, 0.5)
                .SShape("sshape", -0.5, 0.5, height: 0.9)
                .PiShape("pishape", -1, -0.2, 0.2, 1)
                .Ramp("ramp", 0.5, -0.5)
                .Rectangle("rectangle", -0.3, 0.3)
                .Cosine("cosine", 0, 1)
                .Concave("concave", 0, 1)
                .Spike("spike", 0, 0.5)
                .Binary("binary", 0, double.NegativeInfinity)
                .Discrete("discrete", [(-1, 0.2), (0, 1), (0.5, 0.5), (1, 0)], 0.8))
            .Output("y", 0, 1, v => v
                .Triangle("t", 0, 0.2, 0.4)
                .Gaussian("g", 0.5, 0.1)
                .Bell("b", 0.7, 0.1, 2, height: 0.8)
                .Rectangle("r", 0.8, 1)
                .Discrete("d", [(0, 0), (0.5, 1), (1, 0)], 1.0))
            .Rules("""
                if x is triangle or w is zshape then y is t
                if x is trapezoid and w is sshape then y is g
                if x is gaussian or x is gaussprod or w is pishape then y is b
                if x is bell and w is ramp then y is r with 0.6
                if x is sigmoid or w is rectangle then y is d
                if x is sigdiff and w is cosine then y is t
                if x is sigprod or w is concave then y is g
                if w is spike or w is binary or w is discrete then y is r
                """)
            .Build();

    /// <summary>Every MATLAB membership function, with negation, don't-care, weights and both connectives.</summary>
    private static FuzzySystem MatlabTerms() =>
        FuzzySystem.Mamdani()
            .Named("matlab terms")
            .Aggregation(SNorm.AlgebraicSum)
            .Defuzzifier(Defuzzifier.Bisector(Integration.Riemann(101)))
            .Input("x", 0, 10, v => v
                .Triangle("tri", 0, 0, 5)
                .Trapezoid("trap", 2, 4, 6, 8)
                .Gaussian("gauss", 5, 1.3)
                .GaussianProduct("gauss2", 3, 1, 6, 1.5)
                .Bell("bell", 5, 1.2, 3))
            .Input("w", -1, 1, v => v
                .Sigmoid("sig", 0, 4)
                .SigmoidDifference("dsig", -0.5, 8, 8, 0.5)
                .SigmoidProduct("psig", -0.5, 8, -8, 0.5)
                .ZShape("zed", -0.5, 0.5))
            .Input("u", 0, 1, v => v
                .SShape("s", 0.2, 0.8)
                .PiShape("pi", 0.1, 0.3, 0.6, 0.9)
                .Ramp("up", 0.2, 0.8)
                .Ramp("down", 0.8, 0.2))
            .Output("y", 0, 1, v => v
                .Triangle("low", 0, 0.2, 0.4)
                .Trapezoid("mid", 0.3, 0.4, 0.6, 0.7)
                .Gaussian("high", 0.8, 0.1)
                .SShape("max", 0.85, 1))
            .Output("z", -5, 5, v => v
                .Bell("zero", 0, 1, 2)
                .Sigmoid("pos", 2, 3)
                .ZShape("neg", -4, -1))
            .Rules("""
                if x is tri and w is sig and u is s then y is low and z is zero
                if x is not trap or w is dsig then y is mid
                if w is not psig and u is not pi then y is high and z is pos with 0.75
                if x is gauss or u is up then z is neg
                if x is gauss2 and w is zed then y is max with 0.5
                if x is bell or w is not zed or u is down then y is low and z is pos
                """)
            .Build();

    private static FuzzySystem Sugeno() =>
        FuzzySystem.Sugeno()
            .Named("sugeno")
            .Input("a", 0, 10, v => v.Ramp("low", 10, 0).Ramp("high", 0, 10).Triangle("mid", 2, 5, 8))
            .Input("b", -5, 5, v => v.Trapezoid("neg", -5, -5, -1, 1).Trapezoid("pos", -1, 1, 5, 5))
            .Output("p", -100, 100, v => v.Default(double.NaN).Constant("flat", 7).Linear("plane", [2, -1.5], 5).Linear("other", [-1, 0.25], 0))
            .Output("q", -20, 20, v => v.ClampToRange().Default(3).Constant("c1", -50).Constant("c2", 60))
            .Rules("""
                if a is low and b is neg then p is plane and q is c1
                if a is high or b is pos then p is other with 0.4
                if a is not mid and b is not neg then p is flat and q is c2
                if a is mid then q is c1 with 0.2
                """)
            .Build();

    private static FuzzySystem SugenoMixedDefuzzifiers() =>
        Sugeno().ToBuilder().Output("q", v => v.Defuzzifier(Defuzzifier.WeightedSum)).Build();

    private static FuzzySystem Tsukamoto() =>
        FuzzySystem.Tsukamoto()
            .Input("x", 0, 10, v => v.Gaussian("lo", 2, 3).Gaussian("hi", 8, 3))
            .Output("y", 0, 100, v => v
                .Sigmoid("s_up", 50, 0.12)
                .Sigmoid("s_down", 40, -0.1)
                .Concave("c_up", 30, 80)
                .Ramp("r_up", 10, 90)
                .ZShape("shut", 5, 45)
                .SShape("open", 40, 95))
            .Rules("""
                if x is lo then y is s_up with 0.9
                if x is hi then y is s_down with 0.9
                if x is lo or x is hi then y is c_up
                if x is hi then y is r_up and y is open
                if x is very lo then y is shut
                """)
            .Build();

    /// <summary>Every input policy, and output defaults inside, outside and NaN, with and without clamping.</summary>
    private static FuzzySystem Policies() =>
        FuzzySystem.Mamdani()
            .Defuzzifier(Defuzzifier.Centroid(Integration.Midpoint(300)))
            .Input("clamped", 0, 10, v => v.Trapezoid("low", 0, 0, 1, 3).Trapezoid("high", 7, 9, 10, 10))
            .Input("allowed", 0, 10, v => v.OutOfRange(OutOfRangePolicy.Allow).Trapezoid("near", -5, 0, 2, 4).Ramp("far", 6, 12))
            .Input("strict", 0, 10, v => v.OutOfRange(OutOfRangePolicy.Throw).Triangle("all", -10, 5, 20))
            .Output("inside", 0, 100, v => v.ClampToRange().Default(42).Triangle("lo", 10, 25, 40).Triangle("hi", 60, 75, 90))
            .Output("nan", 0, 100, v => v.Default(double.NaN).Triangle("lo", 10, 25, 40).Triangle("hi", 60, 75, 90))
            .Output("above", 0, 100, v => v.ClampToRange().Default(150).Triangle("hi", 60, 75, 90))
            .Output("below", 0, 100, v => v.Default(-20).Triangle("lo", 10, 25, 40))
            .Rules("""
                if clamped is low then inside is lo
                if clamped is high then inside is hi
                if allowed is near and strict is all then nan is lo
                if allowed is far then nan is hi
                if clamped is low and allowed is near then above is hi
                if clamped is high or allowed is far then below is lo
                """)
            .Build();

    private static FuzzySystem PerOutputSettings() =>
        Policies().ToBuilder()
            .Output("nan", v => v.Aggregation(SNorm.BoundedSum).Defuzzifier(Defuzzifier.Bisector(Integration.Exact)))
            .Output("below", v => v.Defuzzifier(Defuzzifier.LargestOfMaxima(Integration.Trapezoid(51))))
            .Build();

    private static FuzzySystem Operators(TNorm and, SNorm or, TNorm implication, SNorm aggregation) =>
        FuzzySystem.Mamdani()
            .And(and)
            .Or(or)
            .Implication(implication)
            .Aggregation(aggregation)
            .Defuzzifier(Defuzzifier.Centroid(Integration.Midpoint(128)))
            .Input("t", 0, 40, v => v.Trapezoid("cold", -5, 0, 8, 18).Triangle("warm", 12, 22, 32).Trapezoid("hot", 26, 34, 45, 50))
            .Input("h", 0, 100, v => v.Trapezoid("dry", -10, 0, 20, 50).Trapezoid("humid", 40, 70, 110, 120))
            .Output("speed", 0, 100, v => v.Triangle("slow", 0, 15, 40).Triangle("medium", 25, 50, 75).Triangle("fast", 60, 85, 100))
            .Rules("""
                if t is hot and h is humid then speed is fast
                if t is warm and h is humid then speed is medium
                if t is cold or h is dry then speed is slow
                if t is not cold and h is not dry then speed is medium with 0.8
                if h is humid then speed is fast with 0.5
                if t is warm or h is not humid then speed is slow
                """)
            .Build();

    private static FuzzySystem Defuzzifiers() =>
        FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.Ramp("up", 0, 1).Ramp("down", 1, 0))
            .Output("centroid", 0, 1, v => v.Triangle("a", 0, 0.3, 0.6).Trapezoid("b", 0.4, 0.6, 0.8, 1))
            .Output("bisector", 0, 1, v => v.Defuzzifier(Defuzzifier.Bisector(Integration.Riemann(1001))).Triangle("a", 0, 0.3, 0.6).Trapezoid("b", 0.4, 0.6, 0.8, 1))
            .Output("mom", 0, 1, v => v.Defuzzifier(Defuzzifier.MeanOfMaxima(Integration.Exact)).Triangle("a", 0, 0.3, 0.6).Trapezoid("b", 0.4, 0.6, 0.8, 1))
            .Output("som", 0, 1, v => v.Defuzzifier(Defuzzifier.SmallestOfMaxima(Integration.Midpoint(64))).Triangle("a", 0, 0.3, 0.6).Trapezoid("b", 0.4, 0.6, 0.8, 1))
            .Output("lom", 0, 1, v => v.Defuzzifier(Defuzzifier.LargestOfMaxima(Integration.Trapezoid(77))).Triangle("a", 0, 0.3, 0.6).Trapezoid("b", 0.4, 0.6, 0.8, 1))
            .Rules("""
                if x is up then centroid is a and bisector is a and mom is a and som is a and lom is a
                if x is down then centroid is b and bisector is b and mom is b and som is b and lom is b
                """)
            .Build();
}
