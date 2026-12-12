using Lotfi.IO;
using Lotfi.Tests.Support;

namespace Lotfi.Tests.IO;

public class FisWriteTests
{
    [Fact]
    public void Writes_the_MATLAB_layout_with_MATLAB_parameter_order()
    {
        var system = FuzzySystem.Mamdani()
            .Named("tipper")
            .Defuzzifier(Defuzzifier.Centroid(Integration.Riemann(101)))
            .Input("service", 0, 10, v => v.Gaussian("poor", center: 0, sigma: 1.5).Bell("good", center: 5, width: 2, slope: 4))
            .Input("food", 0, 10, v => v.Trapezoid("rancid", 0, 0, 1, 3).Sigmoid("delicious", inflection: 8, slope: 2))
            .Output("tip", 0, 30, v => v.Triangle("cheap", 0, 5, 10).GaussianProduct("generous", center1: 20, sigma1: 2, center2: 25, sigma2: 3))
            .Rules("""
                if service is poor or food is rancid then tip is cheap
                if food is not rancid and service is good then tip is generous with 0.5
                if food is delicious then tip is generous
                """)
            .Build();

        Assert.Equal(
            """
            [System]
            Name='tipper'
            Type='mamdani'
            Version=2.0
            NumInputs=2
            NumOutputs=1
            NumRules=3
            AndMethod='min'
            OrMethod='max'
            ImpMethod='min'
            AggMethod='max'
            DefuzzMethod='centroid'

            [Input1]
            Name='service'
            Range=[0 10]
            % lotfi: out-of-range Clamp
            NumMFs=2
            MF1='poor':'gaussmf',[1.5 0]
            MF2='good':'gbellmf',[2 4 5]

            [Input2]
            Name='food'
            Range=[0 10]
            % lotfi: out-of-range Clamp
            NumMFs=2
            MF1='rancid':'trapmf',[0 0 1 3]
            MF2='delicious':'sigmf',[2 8]

            [Output1]
            Name='tip'
            Range=[0 30]
            NumMFs=2
            MF1='cheap':'trimf',[0 5 10]
            MF2='generous':'gauss2mf',[2 20 3 25]

            [Rules]
            1 1, 1 (1) : 2
            2 -1, 2 (0.5) : 1
            0 2, 2 (1) : 1

            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            FisFormat.Write(system));
    }

    [Fact]
    public void Writes_the_other_MATLAB_functions_and_Sugeno_consequents()
    {
        // Inputs that are evaluated outside their range as given, as MATLAB does, need no directive.
        var system = FuzzySystem.Sugeno()
            .Defuzzifier(Defuzzifier.WeightedSum)
            .Input("x", 0, 10, v => v.OutOfRange(OutOfRangePolicy.Allow)
                .SigmoidDifference("dsig", left: 2, rising: 3, falling: -3, right: 8)
                .SigmoidProduct("psig", left: 2, rising: 3, falling: -3, right: 8)
                .ZShape("z", 3, 7)
                .ZShape("step", 5, 5)
                .SShape("s", 3, 7)
                .PiShape("pi", 1, 3, 6, 9)
                .Ramp("up", 2, 8)
                .Ramp("down", 8, 2))
            .Input("w", -1, 1, v => v.OutOfRange(OutOfRangePolicy.Allow).Triangle("t", -1, 0, 1))
            .Output("y", -10, 10, v => v.Constant("c", -2.5).Linear("plane", [0.5, -1], 0.25))
            .Rule("if x is dsig then y is c")
            .Build();

        var text = FisFormat.Write(system);
        Assert.Contains("Type='sugeno'", text, StringComparison.Ordinal);
        Assert.Contains("AndMethod='prod'\nOrMethod='probor'\nImpMethod='prod'\nAggMethod='sum'\nDefuzzMethod='wtsum'\n", text, StringComparison.Ordinal);
        Assert.Contains(
            """
            MF1='dsig':'dsigmf',[3 2 -3 8]
            MF2='psig':'psigmf',[3 2 -3 8]
            MF3='z':'zmf',[3 7]
            MF4='step':'zmf',[5 5]
            MF5='s':'smf',[3 7]
            MF6='pi':'pimf',[1 3 6 9]
            MF7='up':'linsmf',[2 8]
            MF8='down':'linzmf',[2 8]
            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            text,
            StringComparison.Ordinal);
        Assert.Contains("MF1='c':'constant',[-2.5]\nMF2='plane':'linear',[0.5 -1 0.25]\n", text, StringComparison.Ordinal);
        Assert.Contains("[Rules]\n1 0, 1 (1) : 1\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("% lotfi", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_original_names_back_and_escapes_quotes()
    {
        var original = FisFormat.Read("""
            [System]
            Name='Bob''s fan'

            [Input1]
            Name='air temperature'
            Range=[0 40]
            NumMFs=2
            MF1='very cold':'trimf',[0 0 20]
            MF2='it''s hot':'trimf',[20 40 40]

            [Output1]
            Name='speed'
            Range=[0 1]
            NumMFs=1
            MF1='if':'trimf',[0 1 1]

            [Rules]
            -2, 1 (1) : 1
            """);
        var text = FisFormat.Write(original);
        Assert.Contains("Name='Bob''s fan'", text, StringComparison.Ordinal);
        Assert.Contains("Name='air temperature'", text, StringComparison.Ordinal);
        Assert.Contains("MF1='very cold':'trimf',[0 0 20]\nMF2='it''s hot':'trimf',[20 40 40]", text, StringComparison.Ordinal);
        Assert.Contains("MF1='if':'trimf',[0 1 1]", text, StringComparison.Ordinal);
        ModelAssert.SameDefinition(original, FisFormat.Read(text));

        // A display name that would not read back as the same identifier is not written.
        var renamed = original.ToBuilder().Input("air_temperature", v => v.DisplayName("Outside")).Build();
        Assert.Contains("Name='air_temperature'", FisFormat.Write(renamed), StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_settings_that_fis_cannot_store_in_directives()
    {
        var system = FuzzySystem.Mamdani()
            .Input("a", 0, 1, v => v.OutOfRange(OutOfRangePolicy.Allow).Ramp("r", 0, 1))
            .Input("b", 0, 1, v => v.OutOfRange(OutOfRangePolicy.Throw).Ramp("r", 0, 1))
            .Input("c", 0, 1, v => v.Ramp("r", 0, 1))
            .Output("y", 0, 1, v => v.Default(double.NaN).ClampToRange().Triangle("t", 0, 0.5, 1))
            .Output("z", 0, 1, v => v.Defuzzifier(Defuzzifier.Centroid(Integration.Riemann(101))).Default(0.5).Triangle("t", 0, 0.5, 1))
            .Rule("if a is r and b is r and c is r then y is t and z is t")
            .Build();
        var text = FisFormat.Write(system);

        // MATLAB evaluates an input outside its range as given (Allow); Throw and the builder's default Clamp need a directive.
        Assert.Contains("[Input1]\nName='a'\nRange=[0 1]\nNumMFs=1\n", text, StringComparison.Ordinal);
        Assert.Contains("[Input2]\nName='b'\nRange=[0 1]\n% lotfi: out-of-range Throw\nNumMFs=1\n", text, StringComparison.Ordinal);
        Assert.Contains("[Input3]\nName='c'\nRange=[0 1]\n% lotfi: out-of-range Clamp\nNumMFs=1\n", text, StringComparison.Ordinal);
        Assert.Contains("[Output1]\nName='y'\nRange=[0 1]\n% lotfi: integration Auto\n% lotfi: default nan\n% lotfi: clamp-to-range true\nNumMFs=1\n", text, StringComparison.Ordinal);
        Assert.Contains("[Output2]\nName='z'\nRange=[0 1]\nNumMFs=1\n", text, StringComparison.Ordinal);
        ModelAssert.SameDefinition(system, FisFormat.Read(text));
    }

    /// <summary>
    /// MATLAB R2026b has <c>min prod max probor sum</c> built in. Other built-in operators are written with the Octave
    /// toolkit's names; MATLAB's readfis then stops with "Unable to find AND function" unless a function of that name is
    /// on its path (the documented behaviour, observed with matlab_gen.py).
    /// </summary>
    [Fact]
    public void Writes_MATLAB_names_and_the_toolkit_names_for_other_operators()
    {
        static string Methods(TNorm and, SNorm or, TNorm implication, SNorm aggregation) => FisFormat.Write(FuzzySystem.Mamdani()
            .And(and).Or(or).Implication(implication).Aggregation(aggregation)
            .Input("a", 0, 1, v => v.OutOfRange(OutOfRangePolicy.Allow).Ramp("r", 0, 1))
            .Input("b", 0, 1, v => v.OutOfRange(OutOfRangePolicy.Allow).Ramp("r", 0, 1))
            .Output("y", 0, 1, v => v.Defuzzifier(Defuzzifier.Centroid(Integration.Riemann(101))).Triangle("t", 0, 0.5, 1))
            .Rule("if a is r and b is r then y is t")
            .Build());

        Assert.Contains("AndMethod='prod'\nOrMethod='probor'\nImpMethod='min'\nAggMethod='sum'\n", Methods(TNorm.AlgebraicProduct, SNorm.AlgebraicSum, TNorm.Minimum, SNorm.UnboundedSum), StringComparison.Ordinal);
        Assert.Contains(
            "AndMethod='bounded_difference'\nOrMethod='einstein_sum'\nImpMethod='hamacher_product'\nAggMethod='drastic_sum'\n",
            Methods(TNorm.BoundedDifference, SNorm.EinsteinSum, TNorm.HamacherProduct, SNorm.DrasticSum),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Option_sets_the_line_ending()
    {
        var text = FisFormat.Write(Systems.Tipper(), new FisWriteOptions { NewLine = "\r\n" });
        Assert.StartsWith("[System]\r\nName=''\r\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\r\r", text, StringComparison.Ordinal);
        ModelAssert.SameDefinition(Systems.Tipper(), FisFormat.Read(text));
        Assert.Throws<ArgumentException>(() => new FisWriteOptions { NewLine = "|" });
    }

    [Theory]
    [InlineData("Rectangle", "Term 'f' of variable 'x' (Rectangle 0 1) cannot be written to .fis: Rectangle has no MATLAB equivalent")]
    [InlineData("Cosine", "(Cosine 0.5 1) cannot be written to .fis: Cosine has no MATLAB equivalent")]
    [InlineData("Concave", "Concave has no MATLAB equivalent")]
    [InlineData("Spike", "Spike has no MATLAB equivalent")]
    [InlineData("Binary", "Binary has no MATLAB equivalent")]
    [InlineData("Discrete", "Discrete has no MATLAB equivalent")]
    [InlineData("Custom", "Custom has no MATLAB equivalent")]
    [InlineData("Height", "Term 'f' of variable 'x' (Triangle 0 0.5 1 0.8) has height 0.8; MATLAB membership functions have no height")]
    [InlineData("Shoulder", "(Trapezoid -inf -inf 0.2 0.6) cannot be written to .fis: MATLAB membership functions need finite parameters")]
    [InlineData("SStep", "(SShape 0.5 0.5) cannot be written to .fis: an S-shaped step (start = end) behaves differently in MATLAB's smf/pimf")]
    [InlineData("PiStep", "(PiShape 0.2 0.2 0.6 0.8) cannot be written to .fis: an S-shaped step")]
    public void Terms_without_a_MATLAB_equivalent_cannot_be_written(string kind, string fragment)
    {
        var function = kind switch
        {
            "Rectangle" => (MembershipFunction)MembershipFunction.Rectangle(0, 1),
            "Cosine" => MembershipFunction.Cosine(0.5, 1),
            "Concave" => MembershipFunction.Concave(0.5, 1),
            "Spike" => MembershipFunction.Spike(0.5, 1),
            "Binary" => MembershipFunction.Binary(0.5, double.PositiveInfinity),
            "Discrete" => MembershipFunction.Discrete((0, 0), (1, 1)),
            "Custom" => MembershipFunction.Custom(x => x),
            "Height" => MembershipFunction.Triangle(0, 0.5, 1, 0.8),
            "Shoulder" => MembershipFunction.Trapezoid(double.NegativeInfinity, double.NegativeInfinity, 0.2, 0.6),
            "SStep" => MembershipFunction.SShape(0.5, 0.5),
            _ => MembershipFunction.PiShape(0.2, 0.2, 0.6, 0.8),
        };
        var system = FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.Term("f", function))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1))
            .Rule("if x is f then y is t")
            .Build();
        ModelAssert.Error(() => FisFormat.Write(system), 0, fragment);
    }

    [Theory]
    [InlineData("if a is very r then y is t", "Rule 1 ('if a is very r then y is t') cannot be written to .fis: the hedge(s) 'very' have no .fis form; only 'not' (a negative index) is supported")]
    [InlineData("if a is not not r then y is t", "the hedge(s) 'not not' have no .fis form")]
    [InlineData("if a is somewhat r and b is r then y is t", "the hedge(s) 'somewhat' have no .fis form")]
    [InlineData("if a is r and b is r or b is s then y is t", "it mixes 'and' and 'or', but a .fis rule joins all its propositions with one connective")]
    [InlineData("if (a is r or b is r) and b is s then y is t", "it mixes 'and' and 'or'")]
    [InlineData("if a is r or a is s then y is t", "it uses input 'a' twice, but a .fis rule holds one term per input")]
    [InlineData("if a is r then y is t and y is u", "it concludes output 'y' twice, but a .fis rule holds one term per output")]
    public void Rules_without_a_fis_form_cannot_be_written(string rule, string fragment)
    {
        var system = FuzzySystem.Mamdani()
            .Input("a", 0, 1, v => v.Ramp("r", 0, 1).Ramp("s", 1, 0))
            .Input("b", 0, 1, v => v.Ramp("r", 0, 1).Ramp("s", 1, 0))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1).Triangle("u", 0.5, 1, 1))
            .Rule(rule)
            .Build();
        ModelAssert.Error(() => FisFormat.Write(system), 0, fragment);
    }

    [Fact]
    public void Systems_without_a_fis_form_cannot_be_written()
    {
        var tsukamoto = FuzzySystem.Tsukamoto()
            .Input("x", 0, 1, v => v.Ramp("r", 0, 1))
            .Output("y", 0, 1, v => v.Ramp("up", 0, 1))
            .Rule("if x is r then y is up")
            .Build();
        ModelAssert.Error(() => FisFormat.Write(tsukamoto), 0, "Tsukamoto systems cannot be written to .fis, which has Mamdani and Sugeno systems only; use .fll");

        static FuzzySystemBuilder TwoOutputs() => FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.Ramp("r", 0, 1))
            .Output("a", 0, 1, v => v.Triangle("t", 0, 0.5, 1))
            .Output("b", 0, 1, v => v.Triangle("t", 0, 0.5, 1))
            .Rule("if x is r then a is t and b is t");
        ModelAssert.Error(() => FisFormat.Write(TwoOutputs().Output("b", v => v.Aggregation(SNorm.BoundedSum)).Build()), 0, "Outputs 'a' and 'b' use different aggregations or defuzzifiers (Maximum/Centroid and BoundedSum/Centroid); a .fis file has one AggMethod and one DefuzzMethod for all outputs");
        ModelAssert.Error(() => FisFormat.Write(TwoOutputs().Output("b", v => v.Defuzzifier(Defuzzifier.Bisector())).Build()), 0, "(Maximum/Centroid and Maximum/Bisector)");

        // Different integrations are fine: each output keeps its own in a directive.
        var integrations = TwoOutputs().Output("b", v => v.Defuzzifier(Defuzzifier.Centroid(Integration.Riemann(11)))).Build();
        ModelAssert.SameDefinition(integrations, FisFormat.Read(FisFormat.Write(integrations)));

        ModelAssert.Error(() => FisFormat.Write(TwoOutputs().Implication(new HalfNorm()).Build()), 0, "The implication 'Half' is a custom T-norm, which cannot be written to .fis");
        ModelAssert.Error(() => FisFormat.Write(TwoOutputs().Named("a\rb").Build()), 0, "The system name 'a\rb' contains a line break, which cannot be written to .fis");
    }

    private sealed class HalfNorm() : TNorm("Half")
    {
        public override double Compute(double a, double b) => 0.5 * a * b;
    }
}
