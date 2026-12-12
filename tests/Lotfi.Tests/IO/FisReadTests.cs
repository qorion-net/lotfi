using Lotfi.IO;
using Lotfi.Membership;

namespace Lotfi.Tests.IO;

public class FisReadTests
{
    /// <summary>A MATLAB Mamdani system with negation, don't-care, weights and both connectives.</summary>
    private const string Fan = """
        [System]
        Name='fan'
        Type='mamdani'
        Version=2.0
        NumInputs=2
        NumOutputs=1
        NumRules=6
        AndMethod='min'
        OrMethod='max'
        ImpMethod='min'
        AggMethod='max'
        DefuzzMethod='centroid'

        [Input1]
        Name='temperature'
        Range=[0 40]
        NumMFs=3
        MF1='cold':'trapmf',[-5 0 8 18]
        MF2='warm':'trimf',[12 22 32]
        MF3='hot':'trapmf',[26 34 45 50]

        [Input2]
        Name='humidity'
        Range=[0 100]
        NumMFs=2
        MF1='dry':'trapmf',[-10 0 20 50]
        MF2='humid':'trapmf',[40 70 110 120]

        [Output1]
        Name='speed'
        Range=[0 100]
        NumMFs=3
        MF1='slow':'trimf',[0 15 40]
        MF2='medium':'trimf',[25 50 75]
        MF3='fast':'trimf',[60 85 100]

        [Rules]
        3 2, 3 (1) : 1
        2 2, 2 (1) : 1
        1 1, 1 (1) : 2
        -1 -1, 2 (0.8) : 1
        0 2, 3 (0.5) : 1
        2 -2, 1 (1) : 2
        """;

    [Fact]
    public void Reads_a_MATLAB_Mamdani_system()
    {
        var system = FisFormat.Read(Fan);

        Assert.Equal("fan", system.Name);
        Assert.Equal(SystemKind.Mamdani, system.Kind);
        Assert.Same(TNorm.Minimum, system.Conjunction);
        Assert.Same(SNorm.Maximum, system.Disjunction);
        Assert.Same(TNorm.Minimum, system.Implication);
        Assert.Same(SNorm.Maximum, system.Outputs[0].Aggregation);
        Assert.Equal(Defuzzifier.Centroid(Integration.Riemann(101)), system.Outputs[0].Defuzzifier);
        Assert.All(system.Inputs, v => Assert.Equal(OutOfRangePolicy.Allow, v.OutOfRange));
        Assert.Equal(50.0, system.Outputs[0].DefaultValue);
        Assert.False(system.Outputs[0].ClampToRange);
        Assert.Equal(
            [
                "if temperature is hot and humidity is humid then speed is fast",
                "if temperature is warm and humidity is humid then speed is medium",
                "if temperature is cold or humidity is dry then speed is slow",
                "if temperature is not cold and humidity is not dry then speed is medium with 0.8",
                "if humidity is humid then speed is fast with 0.5",
                "if temperature is warm or humidity is not humid then speed is slow",
            ],
            system.Rules.Select(r => r.Text));
        Assert.Equal("Trapezoid -5 0 8 18", system.Inputs["temperature"].Terms["cold"].Function.ToString());

        var inCode = FuzzySystem.Mamdani()
            .Named("fan")
            .Defuzzifier(Defuzzifier.Centroid(Integration.Riemann(101)))
            .Input("temperature", 0, 40, v => v.OutOfRange(OutOfRangePolicy.Allow).Trapezoid("cold", -5, 0, 8, 18).Triangle("warm", 12, 22, 32).Trapezoid("hot", 26, 34, 45, 50))
            .Input("humidity", 0, 100, v => v.OutOfRange(OutOfRangePolicy.Allow).Trapezoid("dry", -10, 0, 20, 50).Trapezoid("humid", 40, 70, 110, 120))
            .Output("speed", 0, 100, v => v.Triangle("slow", 0, 15, 40).Triangle("medium", 25, 50, 75).Triangle("fast", 60, 85, 100))
            .Rules(string.Join("\n", system.Rules.Select(r => r.Text)))
            .Build();
        ModelAssert.SameEvaluation(inCode, system);
    }

    /// <summary>
    /// Regression: the reader used to clamp inputs outside the range. MATLAB R2026b's evalfis evaluates the membership
    /// functions at the given value (golden suite matlab-fan-centroid-101): humidity -10 makes dry [-10 0 20 50] 0, not
    /// 1, and gives 35.77266922094509 instead of the 18.33333333333334 of humidity 0.
    /// </summary>
    [Fact]
    public void Evaluates_inputs_outside_the_range_as_given_like_MATLAB()
    {
        var system = FisFormat.Read(Fan);
        Assert.Equal(35.77266922094509, system.Evaluate([20.0, -10.0]).Value, 1e-9);
        Assert.Equal(18.33333333333334, system.Evaluate([20.0, 0.0]).Value, 1e-9);
        Assert.Equal(41.22840198749805, system.Evaluate([-4.0, 50.0]).Value, 1e-9);

        var clamped = FisFormat.Read(Fan.Replace("Range=[0 40]", "Range=[0 40]\n% lotfi: out-of-range Clamp", StringComparison.Ordinal));
        Assert.Equal(OutOfRangePolicy.Clamp, clamped.Inputs[0].OutOfRange);
        Assert.Equal(clamped.Evaluate([0.0, 50.0]).Value, clamped.Evaluate([-4.0, 50.0]).Value);
    }

    [Fact]
    public void Maps_every_MATLAB_membership_function_with_its_parameter_order()
    {
        var system = FisFormat.Read("""
            [System]
            Name='probe'
            Type='mamdani'
            NumInputs=1
            NumOutputs=1
            NumRules=1

            [Input1]
            Name='x'
            Range=[0 10]
            NumMFs=13
            MF1='tri':'trimf',[2 5 8]
            MF2='trap':'trapmf',[1 3 6 9]
            MF3='gauss':'gaussmf',[1.3 5]
            MF4='gauss2':'gauss2mf',[1 3 1.5 6]
            MF5='bell':'gbellmf',[1.2 3 5]
            MF6='sig':'sigmf',[-1.5 5]
            MF7='dsig':'dsigmf',[3 2 -3 8]
            MF8='psig':'psigmf',[3 2 -3 8]
            MF9='z':'zmf',[3 7]
            MF10='s':'smf',[3 7]
            MF11='pi':'pimf',[1 3 6 9]
            MF12='linz':'linzmf',[2 8]
            MF13='lins':'linsmf',[2 8]

            [Output1]
            Name='y'
            Range=[0 1]
            NumMFs=1
            MF1='t':'trimf',[0 0.5 1]

            [Rules]
            1, 1 (1) : 1
            """);

        var terms = system.Inputs["x"].Terms;
        T Term<T>(string name) where T : MembershipFunction => Assert.IsType<T>(terms[name].Function);

        Assert.Equal([2.0, 5.0, 8.0], Term<Triangle>("tri").Parameters);
        Assert.Equal([1.0, 3.0, 6.0, 9.0], Term<Trapezoid>("trap").Parameters);
        Assert.Equal((5.0, 1.3), (Term<Gaussian>("gauss").Center, Term<Gaussian>("gauss").Sigma));
        var gauss2 = Term<GaussianProduct>("gauss2");
        Assert.Equal((3.0, 1.0, 6.0, 1.5), (gauss2.Center1, gauss2.Sigma1, gauss2.Center2, gauss2.Sigma2));
        Assert.Equal((5.0, 1.2, 3.0), (Term<Bell>("bell").Center, Term<Bell>("bell").Width, Term<Bell>("bell").Slope));
        Assert.Equal((5.0, -1.5), (Term<Sigmoid>("sig").Inflection, Term<Sigmoid>("sig").Slope));
        var dsig = Term<SigmoidDifference>("dsig");
        Assert.Equal((2.0, 3.0, -3.0, 8.0), (dsig.Left, dsig.Rising, dsig.Falling, dsig.Right));
        var psig = Term<SigmoidProduct>("psig");
        Assert.Equal((2.0, 3.0, -3.0, 8.0), (psig.Left, psig.Rising, psig.Falling, psig.Right));
        Assert.Equal((3.0, 7.0), (Term<ZShape>("z").Start, Term<ZShape>("z").End));
        Assert.Equal((3.0, 7.0), (Term<SShape>("s").Start, Term<SShape>("s").End));
        Assert.Equal([1.0, 3.0, 6.0, 9.0], Term<PiShape>("pi").Parameters);
        Assert.Equal((8.0, 2.0), (Term<Ramp>("linz").Start, Term<Ramp>("linz").End));
        Assert.Equal((2.0, 8.0), (Term<Ramp>("lins").Start, Term<Ramp>("lins").End));

        // The MATLAB definitions, written out independently.
        static double Sig(double x, double a, double c) => 1 / (1 + Math.Exp(-a * (x - c)));
        static double S(double x, double a, double b) =>
            x <= a ? 0 : x <= (a + b) / 2 ? 2 * Math.Pow((x - a) / (b - a), 2) : x <= b ? 1 - (2 * Math.Pow((x - b) / (b - a), 2)) : 1;
        var matlab = new Dictionary<string, Func<double, double>>
        {
            ["tri"] = x => Math.Max(Math.Min((x - 2) / 3, (8 - x) / 3), 0),
            ["trap"] = x => Math.Max(Math.Min(Math.Min((x - 1) / 2, 1), (9 - x) / 3), 0),
            ["gauss"] = x => Math.Exp(-Math.Pow(x - 5, 2) / (2 * 1.3 * 1.3)),
            ["gauss2"] = x => (x < 3 ? Math.Exp(-Math.Pow(x - 3, 2) / 2) : 1) * (x > 6 ? Math.Exp(-Math.Pow(x - 6, 2) / (2 * 1.5 * 1.5)) : 1),
            ["bell"] = x => 1 / (1 + Math.Pow(Math.Abs((x - 5) / 1.2), 2 * 3)),
            ["sig"] = x => Sig(x, -1.5, 5),
            ["dsig"] = x => Math.Abs(Sig(x, 3, 2) - Sig(x, -3, 8)),
            ["psig"] = x => Sig(x, 3, 2) * Sig(x, -3, 8),
            ["z"] = x => 1 - S(x, 3, 7),
            ["s"] = x => S(x, 3, 7),
            ["pi"] = x => S(x, 1, 3) * (1 - S(x, 6, 9)),
            ["linz"] = x => x < 2 ? 1 : x > 8 ? 0 : (8 - x) / 6,
            ["lins"] = x => x < 2 ? 0 : x > 8 ? 1 : (x - 2) / 6,
        };
        foreach (var (name, f) in matlab)
        {
            for (var x = -1.0; x <= 11.0; x += 0.0625)
            {
                Assert.True(Math.Abs(f(x) - terms[name].Membership(x)) <= 1e-12, $"{name}({x}): MATLAB {f(x)}, Lotfi {terms[name].Membership(x)}");
            }
        }
    }

    [Fact]
    public void Reads_a_Sugeno_system_with_constant_and_linear_outputs()
    {
        var system = FisFormat.Read("""
            [System]
            Name='sugeno'
            Type='sugeno'
            NumInputs=2
            NumOutputs=1
            NumRules=3
            AndMethod='prod'
            OrMethod='probor'
            ImpMethod='prod'
            AggMethod='sum'
            DefuzzMethod='wtaver'

            [Input1]
            Name='a'
            Range=[0 10]
            NumMFs=2
            MF1='low':'linzmf',[0 10]
            MF2='high':'linsmf',[0 10]

            [Input2]
            Name='b'
            Range=[-5 5]
            NumMFs=1
            MF1='mid':'trimf',[-5 0 5]

            [Output1]
            Name='y'
            Range=[-100 100]
            NumMFs=2
            MF1='flat':'constant',[7]
            MF2='plane':'linear',[2 -1.5 5]

            [Rules]
            1 1, 2 (1) : 1
            2 0, 1 (0.5) : 1
            2 -1, 1 (1) : 2
            """);

        Assert.Equal(SystemKind.Sugeno, system.Kind);
        Assert.Same(TNorm.AlgebraicProduct, system.Conjunction);
        Assert.Same(SNorm.AlgebraicSum, system.Disjunction);
        Assert.Same(SNorm.UnboundedSum, system.Outputs[0].Aggregation);
        Assert.Equal(Defuzzifier.WeightedAverage, system.Outputs[0].Defuzzifier);
        var plane = Assert.IsType<Linear>(system.Outputs[0].Terms["plane"].Function);
        Assert.Equal([2.0, -1.5], plane.Coefficients);
        Assert.Equal(5.0, plane.Intercept);
        Assert.Equal(7.0, Assert.IsType<Constant>(system.Outputs[0].Terms["flat"].Function).Value);

        // a = 2, b = 1: low 0.8, high 0.2, mid 0.8. Rule 3: or(0.2, 1 - 0.8) by probor.
        var (w1, w2, w3) = (0.8 * 0.8, 0.5 * 0.2, 0.2 + 0.2 - (0.2 * 0.2));
        var expected = ((w1 * ((2 * 2) - 1.5 + 5)) + (w2 * 7) + (w3 * 7)) / (w1 + w2 + w3);
        Assert.Equal(expected, system.Evaluate(("a", 2.0), ("b", 1.0)).Value, 12);
    }

    [Theory]
    [InlineData("AndMethod", "min", "Minimum")]
    [InlineData("AndMethod", "prod", "AlgebraicProduct")]
    [InlineData("AndMethod", "algebraic_product", "AlgebraicProduct")]
    [InlineData("AndMethod", "bounded_difference", "BoundedDifference")]
    [InlineData("AndMethod", "drastic_product", "DrasticProduct")]
    [InlineData("AndMethod", "einstein_product", "EinsteinProduct")]
    [InlineData("AndMethod", "hamacher_product", "HamacherProduct")]
    [InlineData("AndMethod", "nilpotent_minimum", "NilpotentMinimum")]
    [InlineData("ImpMethod", "PROD", "AlgebraicProduct")]
    [InlineData("OrMethod", "max", "Maximum")]
    [InlineData("OrMethod", "probor", "AlgebraicSum")]
    [InlineData("OrMethod", "algebraic_sum", "AlgebraicSum")]
    [InlineData("OrMethod", "sum", "UnboundedSum")]
    [InlineData("OrMethod", "bounded_sum", "BoundedSum")]
    [InlineData("OrMethod", "drastic_sum", "DrasticSum")]
    [InlineData("OrMethod", "einstein_sum", "EinsteinSum")]
    [InlineData("OrMethod", "hamacher_sum", "HamacherSum")]
    [InlineData("OrMethod", "nilpotent_maximum", "NilpotentMaximum")]
    [InlineData("OrMethod", "normalized_sum", "NormalizedSum")]
    [InlineData("AggMethod", "sum", "UnboundedSum")]
    [InlineData("AggMethod", "probor", "AlgebraicSum")]
    public void Maps_MATLAB_FuzzyLite_and_Octave_method_names(string key, string value, string expected)
    {
        var system = FisFormat.Read(Fan.Replace(key + "='" + (key is "OrMethod" or "AggMethod" ? "max" : "min") + "'", $"{key}='{value}'", StringComparison.Ordinal));
        var actual = key switch
        {
            "AndMethod" => system.Conjunction.Name,
            "ImpMethod" => system.Implication.Name,
            "OrMethod" => system.Disjunction.Name,
            _ => system.Outputs[0].Aggregation.Name,
        };
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("centroid", DefuzzifierKind.Centroid)]
    [InlineData("bisector", DefuzzifierKind.Bisector)]
    [InlineData("mom", DefuzzifierKind.MeanOfMaxima)]
    [InlineData("som", DefuzzifierKind.SmallestOfMaxima)]
    [InlineData("LOM", DefuzzifierKind.LargestOfMaxima)]
    public void Integrates_Mamdani_outputs_like_evalfis_unless_told_otherwise(string method, DefuzzifierKind kind)
    {
        var text = Fan.Replace("DefuzzMethod='centroid'", $"DefuzzMethod='{method}'", StringComparison.Ordinal);
        var defuzzifier = FisFormat.Read(text).Outputs[0].Defuzzifier;
        Assert.Equal(kind, defuzzifier.Kind);
        Assert.Equal(Integration.Riemann(101), defuzzifier.Integration);

        var exact = FisFormat.Read(text, new FisReadOptions { Integration = Integration.Auto });
        Assert.Equal(Integration.Auto, exact.Outputs[0].Defuzzifier.Integration);
        Assert.Equal(Integration.Auto, exact.Defuzzifier.Integration);
    }

    [Fact]
    public void Uses_MATLAB_defaults_for_missing_system_keys()
    {
        var mamdani = FisFormat.Read(Minimal("", "'trimf',[0 0.5 1]"));
        Assert.Equal((SystemKind.Mamdani, "Minimum", "Maximum", "Minimum", "Maximum", DefuzzifierKind.Centroid), (mamdani.Kind, mamdani.Conjunction.Name, mamdani.Disjunction.Name, mamdani.Implication.Name, mamdani.Outputs[0].Aggregation.Name, mamdani.Outputs[0].Defuzzifier.Kind));
        Assert.Equal(string.Empty, mamdani.Name);

        var sugeno = FisFormat.Read(Minimal("Type='sugeno'", "'constant',[1]"));
        Assert.Equal((SystemKind.Sugeno, "AlgebraicProduct", "AlgebraicSum", "AlgebraicProduct", "UnboundedSum", DefuzzifierKind.WeightedAverage), (sugeno.Kind, sugeno.Conjunction.Name, sugeno.Disjunction.Name, sugeno.Implication.Name, sugeno.Outputs[0].Aggregation.Name, sugeno.Outputs[0].Defuzzifier.Kind));
    }

    [Fact]
    public void Sanitizes_names_and_keeps_the_originals_as_display_names()
    {
        var system = FisFormat.Read("""
            [System]
            Name='my fan'
            NumInputs=3
            NumOutputs=1

            [Input1]
            Name='air temperature'
            Range=[0 40]
            NumMFs=3
            MF1='very cold':'trimf',[0 0 20]
            MF2='very':'trimf',[10 20 30]
            MF3='very_cold':'trimf',[20 40 40]

            [Input2]
            Name='if'
            Range=[0 1]
            NumMFs=2
            MF1='1st':'trimf',[0 0 1]
            MF2='it''s ok':'trimf',[0 1 1]

            [Input3]
            Name="air_temperature"
            Range=[0 1]
            NumMFs=1
            MF1='':'trimf',[0 0 1]

            [Output1]
            Name='Geschwindigkeit (%)'
            Range=[0 100]
            NumMFs=1
            MF1='slow':'trimf',[0 15 40]

            [Rules]
            1 1 1, 1 (1) : 1
            -3 2 0, 1 (1) : 2
            """);

        Assert.Equal("my fan", system.Name);
        Assert.Equal(["air_temperature", "if_", "air_temperature_2"], system.Inputs.Names);
        Assert.Equal(["air temperature", "if", "air_temperature"], system.Inputs.Select(v => v.DisplayName));
        Assert.Equal(["very_cold", "very_", "very_cold_2"], system.Inputs[0].Terms.Names);
        Assert.Equal(["very cold", "very", "very_cold"], system.Inputs[0].Terms.Select(t => t.DisplayName));
        Assert.Equal(["_1st", "it_s_ok"], system.Inputs[1].Terms.Names);
        Assert.Equal("it's ok", system.Inputs[1].Terms[1].DisplayName);
        Assert.Equal("unnamed", system.Inputs[2].Terms[0].Name);
        Assert.Equal(string.Empty, system.Inputs[2].Terms[0].DisplayName);
        Assert.Equal("Geschwindigkeit____", system.Outputs[0].Name);
        Assert.Equal("Geschwindigkeit (%)", system.Outputs[0].DisplayName);
        Assert.Equal(
            "if air_temperature is very_cold and if_ is _1st and air_temperature_2 is unnamed then Geschwindigkeit____ is slow",
            system.Rules[0].Text);
        Assert.Equal("if air_temperature is not very_cold_2 or if_ is it_s_ok then Geschwindigkeit____ is slow", system.Rules[1].Text);
    }

    [Fact]
    public void Tolerates_comments_spacing_commas_line_endings_and_a_byte_order_mark()
    {
        var text = "﻿% written by hand\r\n[System]\r\n  Name = \"spacey\"  \r\nType='MAMDANI'\r\nNumInputs=1\r\nNumOutputs=1\r\n"
            + "# FuzzyLite-style comment\r\n// another\r\n\r\n[Input1]\r\nName='x' % trailing comment\r\nRange=[ 0 , 1.0E1 ]\r\nNumMFs=1\r\n"
            + "MF1 = 'low' : 'trimf' , [ -1e0, 0.0 , +5 ]\r\n[Output1]\rName=y\rRange=[0,1]\rNumMFs=1\rMF1=hi:trimf,[0 1 1]\r"
            + "[Rules]\n1.000 , 1.000 (1.000) : 1\n";
        var system = FisFormat.Read(text);

        Assert.Equal("spacey", system.Name);
        Assert.Equal((0.0, 10.0), (system.Inputs[0].Min, system.Inputs[0].Max));
        Assert.Equal([-1.0, 0.0, 5.0], system.Inputs[0].Terms["low"].Function.Parameters);
        Assert.Equal("if x is low then y is hi", system.Rules[0].Text);
        Assert.Equal(["x"], system.Inputs.Names);
    }

    [Fact]
    public void Accepts_rule_lines_without_the_comma()
    {
        var system = FisFormat.Read(Fan.Replace("3 2, 3 (1) : 1", "3 2 3 (1) : 1", StringComparison.Ordinal));
        Assert.Equal("if temperature is hot and humidity is humid then speed is fast", system.Rules[0].Text);
    }

    [Fact]
    public void Lotfi_directives_restore_settings_that_fis_cannot_store()
    {
        var text = Fan
            .Replace("Range=[0 40]", "Range=[0 40]\n% lotfi: out-of-range Allow", StringComparison.Ordinal)
            .Replace("Range=[0 100]\nNumMFs=2", "Range=[0 100]\n%lotfi: out-of-range Throw\nNumMFs=2", StringComparison.Ordinal)
            .Replace("Name='speed'", "Name='speed'\n% lotfi: integration Exact\n% lotfi: default nan\n% lotfi: clamp-to-range true", StringComparison.Ordinal);
        var system = FisFormat.Read(text);

        Assert.Equal(OutOfRangePolicy.Allow, system.Inputs[0].OutOfRange);
        Assert.Equal(OutOfRangePolicy.Throw, system.Inputs[1].OutOfRange);
        Assert.Equal(Integration.Exact, system.Outputs[0].Defuzzifier.Integration);
        Assert.True(double.IsNaN(system.Outputs[0].DefaultValue));
        Assert.True(system.Outputs[0].ClampToRange);

        // An explicit integration option wins over the directive.
        Assert.Equal(Integration.Riemann(11), FisFormat.Read(text, new FisReadOptions { Integration = Integration.Riemann(11) }).Outputs[0].Defuzzifier.Integration);
    }

    [Fact]
    public void Gives_each_output_its_own_integration_when_directives_differ()
    {
        var text = """
            [System]
            NumInputs=1
            NumOutputs=2

            [Input1]
            Name='x'
            Range=[0 1]
            NumMFs=1
            MF1='t':'trimf',[0 0.5 1]

            [Output1]
            Name='a'
            Range=[0 1]
            NumMFs=1
            MF1='t':'trimf',[0 0.5 1]

            [Output2]
            Name='b'
            Range=[0 1]
            % lotfi: integration Auto
            NumMFs=1
            MF1='t':'trimf',[0 0.5 1]

            [Rules]
            1, 1 1 (1) : 1
            """;
        var system = FisFormat.Read(text);
        Assert.Equal(Integration.Riemann(101), system.Defuzzifier.Integration);
        Assert.Equal(Integration.Riemann(101), system.Outputs["a"].Defuzzifier.Integration);
        Assert.Equal(Integration.Auto, system.Outputs["b"].Defuzzifier.Integration);
    }

    [Fact]
    public void Reads_under_a_culture_with_a_decimal_comma() =>
        ModelAssert.UnderPolishCulture(() =>
        {
            var system = FisFormat.Read(Fan);
            Assert.Equal(0.8, system.Rules[3].Weight);
            Assert.Equal(0.5, system.Rules[4].Weight);
        });

    private static string Minimal(string type, string outputFunction) => $"""
        [System]
        {type}

        [Input1]
        Name='x'
        Range=[0 1]
        NumMFs=1
        MF1='t':'trimf',[0 0.5 1]

        [Output1]
        Name='y'
        Range=[0 1]
        NumMFs=1
        MF1='o':{outputFunction}

        [Rules]
        1, 1 (1) : 1
        """;
}
