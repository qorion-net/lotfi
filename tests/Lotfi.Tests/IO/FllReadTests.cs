using Lotfi.IO;
using Lotfi.Membership;

namespace Lotfi.Tests.IO;

public class FllReadTests
{
    /// <summary>FuzzyLite 6 output for a tipper, with comments, descriptions and every standard key.</summary>
    private const string Tipper = """
        # A FuzzyLite 6 engine.
        Engine: tipper
        description: Textbook tipping problem
        InputVariable: service
          description: quality of service
          enabled: true
          range: 0.000 10.000
          lock-range: false
          term: poor Trapezoid 0.000 0.000 2.000 4.000
          term: good Triangle 2.000 5.000 8.000
          term: excellent Trapezoid 6.000 8.000 10.000 10.000
        InputVariable: food
          description:
          enabled: true
          range: 0.000 10.000
          lock-range: true
          term: rancid Gaussian 0.000 1.800
          term: delicious Gaussian 10.000 1.800
        OutputVariable: tip
          description: tip in percent
          enabled: true
          range: 0.000 25.000
          lock-range: false
          aggregation: Maximum
          defuzzifier: Centroid 200
          default: nan
          lock-previous: false
          term: cheap Triangle 0.000 5.000 10.000
          term: average Triangle 8.000 13.000 18.000
          term: generous Triangle 15.000 20.000 25.000
        RuleBlock: mamdani
          description: classic rules
          enabled: true
          conjunction: Minimum
          disjunction: Maximum
          implication: AlgebraicProduct
          activation: General
          rule: if service is poor or food is rancid then tip is cheap
          rule: if service is good then tip is average with 0.5
          rule: if service is excellent and food is not rancid then tip is generous
        """;

    [Fact]
    public void Reads_a_FuzzyLite_6_Mamdani_engine()
    {
        var system = FllFormat.Read(Tipper);

        Assert.Equal("tipper", system.Name);
        Assert.Equal(SystemKind.Mamdani, system.Kind);
        Assert.Same(TNorm.Minimum, system.Conjunction);
        Assert.Same(SNorm.Maximum, system.Disjunction);
        Assert.Same(TNorm.AlgebraicProduct, system.Implication);
        Assert.Equal(["service", "food"], system.Inputs.Names);
        Assert.Equal(OutOfRangePolicy.Allow, system.Inputs["service"].OutOfRange);
        Assert.Equal(OutOfRangePolicy.Clamp, system.Inputs["food"].OutOfRange);
        Assert.Equal(["poor", "good", "excellent"], system.Inputs["service"].Terms.Names);
        Assert.Equal("Trapezoid 0 0 2 4", system.Inputs["service"].Terms["poor"].Function.ToString());

        var tip = system.Outputs["tip"];
        Assert.Equal((0.0, 25.0), (tip.Min, tip.Max));
        Assert.Equal(Defuzzifier.Centroid(Integration.Midpoint(200)), tip.Defuzzifier);
        Assert.Same(SNorm.Maximum, tip.Aggregation);
        Assert.True(double.IsNaN(tip.DefaultValue));
        Assert.False(tip.ClampToRange);
        Assert.Equal(
            [
                "if service is poor or food is rancid then tip is cheap",
                "if service is good then tip is average with 0.5",
                "if service is excellent and food is not rancid then tip is generous",
            ],
            system.Rules.Select(r => r.Text));

        var inCode = FuzzySystem.Mamdani()
            .Implication(TNorm.AlgebraicProduct)
            .Defuzzifier(Defuzzifier.Centroid(Integration.Midpoint(200)))
            .Input("service", 0, 10, v => v.OutOfRange(OutOfRangePolicy.Allow)
                .Trapezoid("poor", 0, 0, 2, 4).Triangle("good", 2, 5, 8).Trapezoid("excellent", 6, 8, 10, 10))
            .Input("food", 0, 10, v => v.Gaussian("rancid", 0, 1.8).Gaussian("delicious", 10, 1.8))
            .Output("tip", 0, 25, v => v.Default(double.NaN)
                .Triangle("cheap", 0, 5, 10).Triangle("average", 8, 13, 18).Triangle("generous", 15, 20, 25))
            .Rules("""
                if service is poor or food is rancid then tip is cheap
                if service is good then tip is average with 0.5
                if service is excellent and food is not rancid then tip is generous
                """)
            .Build();
        ModelAssert.SameEvaluation(inCode, system);
    }

    [Fact]
    public void Reads_every_term_type_with_FuzzyLite_parameter_order()
    {
        var system = FllFormat.Read("""
            InputVariable: x
              range: 0 10
              term: triangle Triangle 2 5 8
              term: trapezoid Trapezoid 1 3 6 9
              term: gaussian Gaussian 5 1.3
              term: gaussprod GaussianProduct 3 1 6 1.5
              term: bell Bell 5 1.2 3
              term: sigmoid Sigmoid 5 -1.5
              term: sigdiff SigmoidDifference 2 3 -3 8
              term: sigprod SigmoidProduct 2 3 -3 8
              term: zshape ZShape 3 7
              term: sshape SShape 3 7
              term: pishape PiShape 1 3 6 9
              term: ramp Ramp 8 2
              term: rectangle Rectangle 7 3
              term: cosine Cosine 5 6
              term: concave Concave 4 8
              term: spike Spike 5 4
              term: binary Binary 5 -inf
              term: discrete Discrete 0 0.2 2 0.3 5 1 8 0.2
            OutputVariable: y
              range: 0 1
              defuzzifier: WeightedSum
              term: one Constant 1
            RuleBlock:
              rule: if x is triangle then y is one
            """);

        var terms = system.Inputs["x"].Terms;
        T Term<T>(string name) where T : MembershipFunction => Assert.IsType<T>(terms[name].Function);

        Assert.Equal((2.0, 5.0, 8.0), (Term<Triangle>("triangle").Left, Term<Triangle>("triangle").Top, Term<Triangle>("triangle").Right));
        Assert.Equal((1.0, 3.0, 6.0, 9.0), (Term<Trapezoid>("trapezoid").BottomLeft, Term<Trapezoid>("trapezoid").TopLeft, Term<Trapezoid>("trapezoid").TopRight, Term<Trapezoid>("trapezoid").BottomRight));
        Assert.Equal((5.0, 1.3), (Term<Gaussian>("gaussian").Center, Term<Gaussian>("gaussian").Sigma));
        var gaussProduct = Term<GaussianProduct>("gaussprod");
        Assert.Equal((3.0, 1.0, 6.0, 1.5), (gaussProduct.Center1, gaussProduct.Sigma1, gaussProduct.Center2, gaussProduct.Sigma2));
        Assert.Equal((5.0, 1.2, 3.0), (Term<Bell>("bell").Center, Term<Bell>("bell").Width, Term<Bell>("bell").Slope));
        Assert.Equal((5.0, -1.5), (Term<Sigmoid>("sigmoid").Inflection, Term<Sigmoid>("sigmoid").Slope));
        var difference = Term<SigmoidDifference>("sigdiff");
        Assert.Equal((2.0, 3.0, -3.0, 8.0), (difference.Left, difference.Rising, difference.Falling, difference.Right));
        var product = Term<SigmoidProduct>("sigprod");
        Assert.Equal((2.0, 3.0, -3.0, 8.0), (product.Left, product.Rising, product.Falling, product.Right));
        Assert.Equal((3.0, 7.0), (Term<ZShape>("zshape").Start, Term<ZShape>("zshape").End));
        Assert.Equal((3.0, 7.0), (Term<SShape>("sshape").Start, Term<SShape>("sshape").End));
        Assert.Equal([1.0, 3.0, 6.0, 9.0], Term<PiShape>("pishape").Parameters);
        Assert.Equal((8.0, 2.0), (Term<Ramp>("ramp").Start, Term<Ramp>("ramp").End));
        Assert.Equal((7.0, 3.0), (Term<Rectangle>("rectangle").Start, Term<Rectangle>("rectangle").End));
        Assert.Equal((5.0, 6.0), (Term<Cosine>("cosine").Center, Term<Cosine>("cosine").Width));
        Assert.Equal((4.0, 8.0), (Term<Concave>("concave").Inflection, Term<Concave>("concave").End));
        Assert.Equal((5.0, 4.0), (Term<Spike>("spike").Center, Term<Spike>("spike").Width));
        Assert.Equal((5.0, double.NegativeInfinity), (Term<Binary>("binary").Start, Term<Binary>("binary").Direction));
        Assert.Equal([(0.0, 0.2), (2.0, 0.3), (5.0, 1.0), (8.0, 0.2)], Term<Discrete>("discrete").Points);

        // The same functions built in code evaluate identically.
        Assert.Equal(MembershipFunction.Bell(5, 1.2, 3).Evaluate(4.1), terms["bell"].Membership(4.1));
        Assert.Equal(MembershipFunction.SigmoidDifference(2, 3, -3, 8).Evaluate(6.3), terms["sigdiff"].Membership(6.3));
        Assert.Equal(1.0, terms["binary"].Membership(5));
        Assert.Equal(0.0, terms["binary"].Membership(5.5));
    }

    [Fact]
    public void Reads_heights_as_the_optional_last_parameter()
    {
        var system = FllFormat.Read("""
            InputVariable: x
              range: 0 10
              term: t Triangle 2 5 8 0.6
              term: g Gaussian 5 1.3 0.7
              term: d Discrete 0 0.2 5 1 10 0.1 0.8
              term: plain Discrete 0 0.2 5 1
            OutputVariable: y
              range: 0 1
              defuzzifier: WeightedSum
              term: one Constant 1
            RuleBlock:
              rule: if x is t then y is one
            """);

        var terms = system.Inputs["x"].Terms;
        Assert.Equal(0.6, Assert.IsType<Triangle>(terms["t"].Function).Height);
        Assert.Equal(0.7, Assert.IsType<Gaussian>(terms["g"].Function).Height);
        var discrete = Assert.IsType<Discrete>(terms["d"].Function);
        Assert.Equal(0.8, discrete.Height);
        Assert.Equal(3, discrete.Points.Count);
        Assert.Equal(1.0, Assert.IsType<Discrete>(terms["plain"].Function).Height);
        Assert.Equal(0.6, terms["t"].Membership(5));
    }

    [Fact]
    public void Infers_Takagi_Sugeno_from_Constant_and_Linear_terms()
    {
        var system = FllFormat.Read("""
            Engine: sugeno
            InputVariable: a
              range: 0 10
              term: low Ramp 10 0
              term: high Ramp 0 10
            InputVariable: b
              range: -5 5
              term: any_value Rectangle -5 5
            OutputVariable: y
              range: -100 100
              lock-range: true
              aggregation: none
              defuzzifier: WeightedAverage TakagiSugeno
              default: 0
              term: flat Constant 7
              term: plane Linear 2 -1.5 5
              term: through_origin Linear -1 0.25
            RuleBlock:
              conjunction: AlgebraicProduct
              disjunction: none
              implication: none
              activation: General
              rule: if a is low and b is any_value then y is plane
              rule: if a is high then y is through_origin with 0.5
              rule: if a is high and b is any_value then y is flat
            """);

        Assert.Equal(SystemKind.Sugeno, system.Kind);
        var y = system.Outputs["y"];
        Assert.Equal(Defuzzifier.WeightedAverage, y.Defuzzifier);
        Assert.Same(SNorm.UnboundedSum, y.Aggregation);
        Assert.Same(TNorm.AlgebraicProduct, system.Implication);
        Assert.True(y.ClampToRange);
        Assert.Equal(0.0, y.DefaultValue);
        var plane = Assert.IsType<Linear>(y.Terms["plane"].Function);
        Assert.Equal([2.0, -1.5], plane.Coefficients);
        Assert.Equal(5.0, plane.Intercept);
        var throughOrigin = Assert.IsType<Linear>(y.Terms["through_origin"].Function);
        Assert.Equal([-1.0, 0.25], throughOrigin.Coefficients);
        Assert.Equal(0.0, throughOrigin.Intercept);

        // a = 2: low = 0.8, high = 0.2. z(plane) = 4 - 1.5 + 5, z(origin) = -2 + 0.25, z(flat) = 7.
        var expected = ((0.8 * 7.5) + (0.1 * -1.75) + (0.2 * 7)) / (0.8 + 0.1 + 0.2);
        Assert.Equal(expected, system.Evaluate(("a", 2.0), ("b", 1.0)).Value, 12);
    }

    [Theory]
    [InlineData("WeightedAverage")]
    [InlineData("WeightedAverage Automatic")]
    [InlineData("WeightedAverage Tsukamoto")]
    [InlineData("weightedaverage tsukamoto")]
    public void Infers_Tsukamoto_from_monotonic_terms(string defuzzifier)
    {
        var system = FllFormat.Read($"""
            InputVariable: x
              range: 0 10
              term: lo Ramp 10 0
              term: hi Ramp 0 10
            OutputVariable: y
              range: 0 100
              defuzzifier: {defuzzifier}
              term: down ZShape 10 90
              term: up Sigmoid 50 0.1
              term: c Concave 30 80
              term: r Ramp 10 90
              term: s SShape 10 90
            RuleBlock:
              rule: if x is lo then y is down
              rule: if x is hi then y is up
            """);

        Assert.Equal(SystemKind.Tsukamoto, system.Kind);
        Assert.Equal(Defuzzifier.WeightedAverage, system.Outputs[0].Defuzzifier);
        Assert.Same(TNorm.Minimum, system.Conjunction);
        Assert.False(double.IsNaN(system.Evaluate(("x", 3.0)).Value));
    }

    [Theory]
    [InlineData("Centroid 100", DefuzzifierKind.Centroid, 100)]
    [InlineData("Bisector 300", DefuzzifierKind.Bisector, 300)]
    [InlineData("MeanOfMaximum 50", DefuzzifierKind.MeanOfMaxima, 50)]
    [InlineData("SmallestOfMaximum 7", DefuzzifierKind.SmallestOfMaxima, 7)]
    [InlineData("LargestOfMaximum 2", DefuzzifierKind.LargestOfMaxima, 2)]
    [InlineData("Centroid", DefuzzifierKind.Centroid, 1000)]
    [InlineData("centroid 2.0e2", DefuzzifierKind.Centroid, 200)]
    public void Integral_defuzzifiers_reproduce_FuzzyLite_midpoint_sampling(string defuzzifier, DefuzzifierKind kind, int resolution)
    {
        var output = FllFormat.Read(Mamdani(defuzzifier)).Outputs[0];
        Assert.Equal(kind, output.Defuzzifier.Kind);
        Assert.Equal(Integration.Midpoint(resolution), output.Defuzzifier.Integration);
    }

    [Fact]
    public void Read_options_change_the_default_resolution_or_replace_the_integration()
    {
        Assert.Equal(1000, new FllReadOptions().DefaultResolution);
        Assert.Equal(Integration.Midpoint(100), FllFormat.Read(Mamdani("Centroid"), new FllReadOptions { DefaultResolution = 100 }).Outputs[0].Defuzzifier.Integration);
        Assert.Equal(Integration.Midpoint(300), FllFormat.Read(Mamdani("Centroid 300"), new FllReadOptions { DefaultResolution = 100 }).Outputs[0].Defuzzifier.Integration);

        var exact = FllFormat.Read(Mamdani("Bisector 300"), new FllReadOptions { Integration = Integration.Auto });
        Assert.Equal(Defuzzifier.Bisector(Integration.Auto), exact.Outputs[0].Defuzzifier);
        var directive = FllFormat.Read(Mamdani("Centroid 300", "  # lotfi: integration Exact"), new FllReadOptions { Integration = Integration.Riemann(11) });
        Assert.Equal(Integration.Riemann(11), directive.Outputs[0].Defuzzifier.Integration);

        Assert.Throws<ArgumentOutOfRangeException>(() => new FllReadOptions { DefaultResolution = 0 });
    }

    [Theory]
    [InlineData("integration Auto", IntegrationKind.Auto, 1024)]
    [InlineData("integration Exact", IntegrationKind.Exact, 0)]
    [InlineData("integration Riemann 101", IntegrationKind.Riemann, 101)]
    [InlineData("integration Trapezoid 301", IntegrationKind.Trapezoid, 301)]
    [InlineData("integration Midpoint 64", IntegrationKind.Midpoint, 64)]
    [InlineData("INTEGRATION riemann 11", IntegrationKind.Riemann, 11)]
    public void Lotfi_directives_restore_the_integration(string directive, IntegrationKind kind, int resolution)
    {
        var integration = FllFormat.Read(Mamdani("Centroid 100", $"  #lotfi: {directive}")).Outputs[0].Defuzzifier.Integration!;
        Assert.Equal((kind, resolution), (integration.Kind, integration.Resolution));
        var inline = FllFormat.Read(Mamdani($"Centroid 100 # lotfi: {directive}")).Outputs[0].Defuzzifier.Integration!;
        Assert.Equal(integration, inline);
    }

    [Theory]
    [InlineData("lock-range: true", null, OutOfRangePolicy.Clamp)]
    [InlineData("lock-range: false", null, OutOfRangePolicy.Allow)]
    [InlineData("enabled: true", null, OutOfRangePolicy.Allow)]
    [InlineData("lock-range: false", "# lotfi: out-of-range Throw", OutOfRangePolicy.Throw)]
    [InlineData("lock-range: true", "# lotfi: out-of-range allow", OutOfRangePolicy.Allow)]
    public void Input_lock_range_maps_to_the_out_of_range_policy(string lockRange, string? directive, OutOfRangePolicy expected)
    {
        var system = FllFormat.Read($"""
            InputVariable: x
              range: 0 10
              {lockRange}
              {directive}
              term: t Triangle 0 5 10
            OutputVariable: y
              range: 0 1
              defuzzifier: WeightedSum
              term: one Constant 1
            RuleBlock:
              rule: if x is t then y is one
            """);
        Assert.Equal(expected, system.Inputs["x"].OutOfRange);
    }

    [Theory]
    [InlineData("default: nan", double.NaN)]
    [InlineData("default: NaN", double.NaN)]
    [InlineData("default: 42.000", 42.0)]
    [InlineData("default: -2.5e1", -25.0)]
    [InlineData("default: inf", double.PositiveInfinity)]
    [InlineData("default: -inf", double.NegativeInfinity)]
    [InlineData("default: +infinity", double.PositiveInfinity)]
    [InlineData("description: no default", double.NaN)]
    public void Output_default_follows_FuzzyLite_including_a_missing_default(string line, double expected)
    {
        var system = FllFormat.Read(Mamdani("Centroid 100", "  " + line));
        Assert.Equal(expected, system.Outputs[0].DefaultValue);
    }

    [Fact]
    public void Accepts_FuzzyLite_5_keys()
    {
        var legacy = FllFormat.Read("""
            Engine: legacy
            InputVariable: x
              enabled: true
              range: 0.000 10.000
              term: low Triangle 0 0 6
              term: high Triangle 4 10 10
            OutputVariable: y
              enabled: true
              range: 0.000 1.000
              accumulation: AlgebraicSum
              defuzzifier: Centroid 200
              default: nan
              lock-valid: false
              lock-range: false
              term: small Triangle 0 0 0.6
              term: large Triangle 0.4 1 1
            RuleBlock:
              enabled: true
              conjunction: Minimum
              disjunction: Maximum
              activation: AlgebraicProduct
              rule: if x is low then y is small
              rule: if x is high then y is large
            """);

        Assert.Same(SNorm.AlgebraicSum, legacy.Outputs[0].Aggregation);
        Assert.Same(TNorm.AlgebraicProduct, legacy.Implication);
        var modern = FuzzySystem.Mamdani()
            .Implication(TNorm.AlgebraicProduct)
            .Aggregation(SNorm.AlgebraicSum)
            .Defuzzifier(Defuzzifier.Centroid(Integration.Midpoint(200)))
            .Named("legacy")
            .Input("x", 0, 10, v => v.OutOfRange(OutOfRangePolicy.Allow).Triangle("low", 0, 0, 6).Triangle("high", 4, 10, 10))
            .Output("y", 0, 1, v => v.Default(double.NaN).Triangle("small", 0, 0, 0.6).Triangle("large", 0.4, 1, 1))
            .Rules("""
                if x is low then y is small
                if x is high then y is large
                """)
            .Build();
        ModelAssert.SameEvaluation(modern, legacy);
    }

    [Fact]
    public void Merges_rule_blocks_and_skips_disabled_ones()
    {
        var system = FllFormat.Read("""
            RuleBlock: first
              conjunction: Minimum
              disjunction: Maximum
              implication: Minimum
              rule: if x is low or x is high then y is small
            InputVariable: x
              range: 0 10
              term: low Triangle 0 0 6
              term: high Triangle 4 10 10
            OutputVariable: y
              range: 0 1
              aggregation: Maximum
              defuzzifier: Centroid 100
              term: small Triangle 0 0 0.6
              term: large Triangle 0.4 1 1
            RuleBlock: second
              conjunction: AlgebraicProduct
              disjunction: Maximum
              implication: Minimum
              rule: if x is high and x is not low then y is large
            RuleBlock: disabled
              enabled: false
              conjunction: DrasticProduct
              implication: AlgebraicProduct
              activation: Highest 2
              rule: if x is low then y is large
            """);

        // 'first' declares Minimum but uses no 'and'; 'second' uses AlgebraicProduct, which wins.
        Assert.Same(TNorm.AlgebraicProduct, system.Conjunction);
        Assert.Same(TNorm.Minimum, system.Implication);
        Assert.Equal(
            ["if x is low or x is high then y is small", "if x is high and x is not low then y is large"],
            system.Rules.Select(r => r.Text));
    }

    [Fact]
    public void Uses_kind_defaults_for_operators_that_are_none_and_unused()
    {
        var system = FllFormat.Read("""
            InputVariable: x
              range: 0 10
              term: t Triangle 0 5 10
            OutputVariable: y
              range: 0 1
              defuzzifier: WeightedSum
              term: one Constant 1
            RuleBlock:
              conjunction: none
              disjunction: none
              implication: none
              rule: if x is t then y is one
            """);
        Assert.Same(TNorm.AlgebraicProduct, system.Conjunction);
        Assert.Same(SNorm.AlgebraicSum, system.Disjunction);
    }

    [Fact]
    public void Tolerates_comments_whitespace_line_endings_and_a_byte_order_mark()
    {
        var messy = "﻿# header comment\r\n\r\nEngine:   spaced name  \r\n"
            + "inputvariable:x\r\n\trange:\t0\t10\t# inline comment\r\n\tterm:  t   Triangle   0   5   10\r"
            + "OUTPUTVARIABLE: y\n  RANGE: 0 1\n  Default: .5\n  Defuzzifier: weightedsum\n  term: one constant 1E0\n"
            + "   \n# trailing\nRuleBlock:\n  Rule: if x is t then y is one   \n";
        var system = FllFormat.Read(messy);

        Assert.Equal("spaced name", system.Name);
        Assert.Equal(["x"], system.Inputs.Names);
        Assert.Equal(0.5, system.Outputs[0].DefaultValue);
        Assert.Equal(0.4, system.Evaluate(("x", 2.0)).Value, 12);
    }

    [Fact]
    public void Reads_Unicode_names()
    {
        var system = FllFormat.Read("""
            Engine: restauracja
            InputVariable: obsługa
              range: 0 10
              term: wyśmienita Ramp 5 10
            OutputVariable: napiwek
              range: 0 25
              aggregation: Maximum
              defuzzifier: Centroid 100
              term: hojny Triangle 15 20 25
            RuleBlock: reguły
              conjunction: Minimum
              disjunction: Maximum
              implication: Minimum
              rule: if obsługa is wyśmienita then napiwek is hojny
            """);
        Assert.Equal("if obsługa is wyśmienita then napiwek is hojny", system.Rules[0].Text);
        Assert.Equal(20.0, system.Evaluate(("obsługa", 10.0)).Value, 9);
    }

    [Fact]
    public void Keeps_per_output_operators_and_system_defaults_when_outputs_agree()
    {
        var mixed = FllFormat.Read("""
            InputVariable: x
              range: 0 10
              term: t Triangle 0 5 10
            OutputVariable: a
              range: 0 1
              aggregation: BoundedSum
              defuzzifier: Bisector 300
              term: s Triangle 0 0.5 1
            OutputVariable: b
              range: 0 1
              aggregation: Maximum
              defuzzifier: Centroid 100
              term: s Triangle 0 0.5 1
            RuleBlock:
              conjunction: Minimum
              disjunction: Maximum
              implication: Minimum
              rule: if x is t then a is s and b is s
            """);
        Assert.Same(SNorm.BoundedSum, mixed.Outputs["a"].Aggregation);
        Assert.Same(SNorm.Maximum, mixed.Outputs["b"].Aggregation);
        Assert.Equal(Defuzzifier.Bisector(Integration.Midpoint(300)), mixed.Outputs["a"].Defuzzifier);
        Assert.Equal(Defuzzifier.Centroid(Integration.Midpoint(100)), mixed.Outputs["b"].Defuzzifier);

        var same = FllFormat.Read(Mamdani("Bisector 300"));
        Assert.Equal(Defuzzifier.Bisector(Integration.Midpoint(300)), same.Defuzzifier);
        Assert.Same(SNorm.Maximum, same.Aggregation);
    }

    [Fact]
    public void Reads_hedges_parentheses_and_weights_in_antecedents()
    {
        var system = FllFormat.Read("""
            InputVariable: a
              range: 0 10
              term: on Ramp 0 10
            InputVariable: b
              range: 0 10
              term: on Triangle 0 5 10
            OutputVariable: y
              range: 0 1
              defuzzifier: WeightedSum
              term: one Constant 1
            RuleBlock:
              conjunction: HamacherProduct
              disjunction: HamacherSum
              rule: if (a is not very on or b is somewhat on) and a is extremely seldom on then y is one with 0.25
            """);
        Assert.Equal("if (a is not very on or b is somewhat on) and a is extremely seldom on then y is one with 0.25", system.Rules[0].Text);
        Assert.Same(TNorm.HamacherProduct, system.Conjunction);
        Assert.Same(SNorm.HamacherSum, system.Disjunction);
    }

    [Fact]
    public void Reads_under_a_culture_with_a_decimal_comma() =>
        ModelAssert.UnderPolishCulture(() =>
        {
            var system = FllFormat.Read(Tipper);
            Assert.Equal(1.8, Assert.IsType<Gaussian>(system.Inputs["food"].Terms["rancid"].Function).Sigma);
            Assert.Equal(0.5, system.Rules[1].Weight);
        });

    /// <summary>A one-input Mamdani model with the given defuzzifier and extra output lines.</summary>
    private static string Mamdani(string defuzzifier, string extraOutputLine = "") => $"""
        InputVariable: x
          range: 0 10
          term: low Triangle 0 0 6
          term: high Triangle 4 10 10
        OutputVariable: y
          range: 0 1
          aggregation: Maximum
          defuzzifier: {defuzzifier}
        {extraOutputLine}
          term: small Triangle 0 0 0.6
          term: large Triangle 0.4 1 1
        RuleBlock:
          conjunction: Minimum
          disjunction: Maximum
          implication: Minimum
          rule: if x is low then y is small
          rule: if x is high then y is large
        """;
}
