using Lotfi.IO;

namespace Lotfi.Tests.IO;

public class FllErrorTests
{
    /// <summary>A valid Mamdani model; tests replace or insert lines at known line numbers.</summary>
    private static readonly string[] Base =
    [
        "InputVariable: x",                     // 1
        "  range: 0 10",                        // 2
        "  term: low Triangle 0 0 6",           // 3
        "  term: high Triangle 4 10 10",        // 4
        "OutputVariable: y",                    // 5
        "  range: 0 1",                         // 6
        "  aggregation: Maximum",               // 7
        "  defuzzifier: Centroid 100",          // 8
        "  term: small Triangle 0 0 0.6",       // 9
        "  term: large Triangle 0.4 1 1",       // 10
        "RuleBlock: rules",                     // 11
        "  conjunction: Minimum",               // 12
        "  disjunction: Maximum",               // 13
        "  implication: Minimum",               // 14
        "  rule: if x is low then y is small",  // 15
        "  rule: if x is high then y is large", // 16
    ];

    [Fact]
    public void The_base_model_is_valid() => Assert.Equal(2, FllFormat.Read(string.Join("\n", Base)).Rules.Count);

    [Theory]
    // Structure and keys
    [InlineData(1, "range: 0 1", true, 1, "'range:' must follow an 'Engine:', 'InputVariable:', 'OutputVariable:' or 'RuleBlock:' line")]
    [InlineData(3, "  term low Triangle 0 0 6", false, 3, "expected 'key: value'")]
    [InlineData(3, "  colour: red", true, 3, "unknown key 'colour' in input variable 'x'")]
    [InlineData(3, "  defuzzifier: Centroid 100", true, 3, "'defuzzifier' applies to output variables, not to input variable 'x'")]
    [InlineData(9, "  colour: red", true, 9, "unknown key 'colour' in output variable 'y'")]
    [InlineData(15, "  colour: red", true, 15, "unknown key 'colour' in rule block 'rules'")]
    [InlineData(1, "InputVariable:", false, 1, "InputVariable needs a name")]
    [InlineData(1, "InputVariable: if", false, 1, "'if' is a reserved keyword")]
    [InlineData(5, "OutputVariable: x", false, 5, "a variable with this name already exists")]
    [InlineData(2, "  enabled: false", true, 2, "input variable 'x' is disabled ('enabled: false'); disabled variables are not supported")]
    [InlineData(2, "  enabled: yes", true, 2, "'enabled' must be true or false, but is 'yes'")]
    // Ranges
    [InlineData(2, "  lock-range: false", false, 1, "input variable 'x' has no range; add 'range: <min> <max>'")]
    [InlineData(2, "  range: 10 0", false, 2, "the range of input variable 'x' must be finite with min < max, but is [10, 0]")]
    [InlineData(2, "  range: 0 5 10", false, 2, "'range' needs two numbers (min and max), but has 3")]
    [InlineData(6, "  range: -inf 1", false, 6, "must be finite with min < max")]
    // Terms
    [InlineData(3, "  term: low Triangel 0 0 6", false, 3, "term 'low': unknown term type 'Triangel'; expected 'Triangle', 'Trapezoid'")]
    [InlineData(3, "  term: low Function 2*x", false, 3, "term 'low': Function terms (formulas evaluated at run time) are not supported")]
    [InlineData(3, "  term: low Arc 0 6", false, 3, "term 'low': the pyfuzzylite term type 'Arc' is not supported")]
    [InlineData(3, "  term: low SemiEllipse 0 6", false, 3, "the pyfuzzylite term type 'SemiEllipse' is not supported")]
    [InlineData(3, "  term: low Triangle 0 6", false, 3, "term 'low': Triangle needs 3 parameters and an optional height, but has 2 parameter(s)")]
    [InlineData(3, "  term: low Gaussian 0 1 1 1", false, 3, "Gaussian needs 2 parameters and an optional height, but has 4")]
    [InlineData(3, "  term: low Discrete 1", false, 3, "Discrete needs at least one x y pair and an optional height")]
    [InlineData(3, "  term: low Triangle 5 2 1", false, 3, "term 'low' (Triangle): Triangle requires a ≤ b ≤ c")]
    [InlineData(3, "  term: low Gaussian 0 -1", false, 3, "term 'low' (Gaussian): Gaussian requires a finite, positive sigma")]
    [InlineData(3, "  term: low Discrete 5 0 1 1", false, 3, "Discrete points must be sorted by x")]
    [InlineData(3, "  term: low Triangle 0 0,5 6", false, 3, "term 'low': '0,5' is not a number (use '.' as the decimal separator)")]
    [InlineData(4, "  term: low Triangle 4 10 10", false, 4, "already has a term named 'low'")]
    [InlineData(4, "  term: high Constant 1", false, 4, "term 'high': Constant terms are Takagi-Sugeno consequents and cannot describe input variable 'x'")]
    [InlineData(10, "  term: large Constant 1", false, 10, "term 'large' is a Constant term (a Takagi-Sugeno consequent), but output variable 'y' uses the integral defuzzifier Centroid")]
    // Output settings
    [InlineData(7, "  aggregation: none", false, 7, "output variable 'y' has no aggregation operator ('aggregation: none' or missing), which a Mamdani output needs")]
    [InlineData(7, "  description: no aggregation", false, 5, "has no aggregation operator")]
    [InlineData(7, "  aggregation: Max", false, 7, "unknown S-norm 'Max' for 'aggregation'; expected none or 'Maximum'")]
    [InlineData(8, "  description: no defuzzifier", false, 5, "output variable 'y' has no defuzzifier")]
    [InlineData(8, "  defuzzifier: none", false, 8, "output variable 'y' has 'defuzzifier: none'")]
    [InlineData(8, "  defuzzifier: Middle 100", false, 8, "unknown defuzzifier 'Middle'")]
    [InlineData(8, "  defuzzifier: Centroid 0", false, 8, "the resolution of Centroid must be an integer from 2 to 1000000, but is '0'")]
    [InlineData(8, "  defuzzifier: Centroid 1.5", false, 8, "must be an integer from 2 to 1000000, but is '1.5'")]
    [InlineData(8, "  defuzzifier: Centroid many", false, 8, "must be an integer from 2 to 1000000, but is 'many'")]
    [InlineData(8, "  defuzzifier: Centroid 100 200", false, 8, "takes one optional resolution")]
    [InlineData(8, "  defuzzifier: WeightedAverage Magic", false, 8, "takes an optional type (Automatic, TakagiSugeno or Tsukamoto)")]
    [InlineData(8, "  defuzzifier: WeightedAverageCustom", false, 8, "the defuzzifier 'WeightedAverageCustom' is not supported")]
    [InlineData(8, "  defuzzifier: WeightedAverage", false, 9, "term 'small' (Triangle) is not monotonic, but output variable 'y' uses WeightedAverage")]
    [InlineData(9, "  default: abc", true, 9, "'default' needs a number (or nan), but is 'abc'")]
    [InlineData(9, "  lock-previous: true", true, 9, "'lock-previous: true' (keep the previous output when no rule fires) is not supported")]
    [InlineData(9, "  lock-valid: true", true, 9, "'lock-valid: true'")]
    // Rule blocks
    [InlineData(12, "  conjunction: Minimal", false, 12, "unknown T-norm 'Minimal' for 'conjunction'")]
    [InlineData(14, "  implication: none", false, 14, "rule block 'rules' has no implication operator ('implication: none' or missing), which Mamdani rules need")]
    [InlineData(14, "  description: no implication", false, 11, "has no implication operator")]
    [InlineData(15, "  activation: Highest 2", true, 15, "the activation method 'Highest 2' is not supported; Lotfi evaluates every rule (activation: General)")]
    [InlineData(15, "  activation: Threshold > 0.5", true, 15, "the activation method 'Threshold > 0.5' is not supported")]
    [InlineData(15, "  activation: Sometimes", true, 15, "unknown activation 'Sometimes'")]
    // Rules
    [InlineData(15, "  rule: if x is low then y is very small", false, 15, "hedges are not allowed in consequents, but found 'very small'")]
    [InlineData(15, "  rule: if x is any then y is small", false, 15, "the FuzzyLite hedge 'any' ('x is any') is not supported")]
    [InlineData(15, "  rule: if x is any low then y is small", false, 15, "hedge 'any'")]
    [InlineData(15, "  rule: if x is low y is small", false, 15, "Rule 1, column")]
    [InlineData(15, "  rule: if x is low then y is small with 1.5", false, 15, "the rule weight must be a number in [0, 1], but is '1.5'")]
    [InlineData(16, "  rule: if x is hihg then y is large", false, 16, "Rule 2, column 9: unknown term 'hihg' for variable 'x'. Did you mean 'high'?")]
    [InlineData(16, "  rule: if x is high then z is large", false, 16, "unknown output variable 'z'")]
    [InlineData(16, "  rule: if x is very high then y is large", false, -1, "")]
    // Directives
    [InlineData(12, "  # lotfi: integration Auto", true, 12, "Lotfi directives must appear inside an InputVariable or OutputVariable section")]
    [InlineData(9, "  # lotfi: colour red", true, 9, "the Lotfi directive 'colour' is not valid in output variable 'y'")]
    [InlineData(9, "  # lotfi:", true, 9, "empty Lotfi directive")]
    [InlineData(3, "  # lotfi: integration Auto", true, 3, "the Lotfi directive 'integration' is not valid in input variable 'x'")]
    [InlineData(9, "  # lotfi: out-of-range Throw", true, 9, "the Lotfi directive 'out-of-range' is not valid in output variable 'y'")]
    [InlineData(3, "  # lotfi: out-of-range Sometimes", true, 3, "expected 'out-of-range Clamp', 'out-of-range Allow' or 'out-of-range Throw'")]
    [InlineData(9, "  # lotfi: integration Riemann 1", true, 9, "invalid integration in Lotfi directive")]
    [InlineData(9, "  # lotfi: integration Sometimes", true, 9, "invalid Lotfi directive 'integration Sometimes'")]
    [InlineData(9, "  # lotfi: integration", true, 9, "incomplete Lotfi directive")]
    public void Problems_on_one_line_are_reported_with_that_line(int at, string text, bool insert, int expectedLine, string fragment)
    {
        var lines = Base.ToList();
        if (insert)
        {
            lines.Insert(at - 1, text);
        }
        else
        {
            lines[at - 1] = text;
        }

        var model = string.Join("\n", lines);
        if (expectedLine < 0)
        {
            Assert.NotNull(FllFormat.Read(model)); // control case: a valid variation
            return;
        }

        ModelAssert.Error(() => FllFormat.Read(model), expectedLine, fragment);
    }

    [Fact]
    public void Engine_keys_are_checked()
    {
        ModelAssert.Error(() => FllFormat.Read("Engine: e\ncolour: red\n" + string.Join("\n", Base)), 2, "unknown key 'colour' in the Engine section");
    }

    [Fact]
    public void A_model_without_rules_is_reported_without_a_line()
    {
        var error = ModelAssert.Error(() => FllFormat.Read(string.Join("\n", Base.Take(14))), 0, "The model is invalid: The system has no rules");
        Assert.IsType<FuzzyDefinitionException>(error.InnerException);
    }

    [Fact]
    public void A_connective_without_its_operator_is_reported_on_the_rule()
    {
        var lines = Base.ToArray();
        lines[11] = "  conjunction: none";
        lines[14] = "  rule: if x is low and x is not high then y is small";
        ModelAssert.Error(() => FllFormat.Read(string.Join("\n", lines)), 15, "the rule uses 'and', but rule block 'rules' has no conjunction ('conjunction: none' or missing)");

        lines = Base.ToArray();
        lines[12] = "  disjunction: none";
        lines[15] = "  rule: if x is low or x is high then y is large";
        ModelAssert.Error(() => FllFormat.Read(string.Join("\n", lines)), 16, "the rule uses 'or', but rule block 'rules' has no disjunction");
    }

    [Fact]
    public void Rule_blocks_whose_rules_use_different_operators_cannot_be_merged()
    {
        var model = string.Join("\n", Base) + """

            RuleBlock: more
              conjunction: AlgebraicProduct
              disjunction: Maximum
              implication: Minimum
              rule: if x is low and x is high then y is small
            """;
        var withAnd = model.Replace("rule: if x is low then y is small", "rule: if x is low and x is high then y is large", StringComparison.Ordinal);
        ModelAssert.Error(() => FllFormat.Read(withAnd), 18, "rule blocks 'rules' (line 12) and 'more' use different conjunction operators (Minimum and AlgebraicProduct)");

        var differentImplication = string.Join("\n", Base) + "\nRuleBlock: more\n  implication: AlgebraicProduct\n  rule: if x is low then y is large";
        ModelAssert.Error(() => FllFormat.Read(differentImplication), 18, "use different implication operators (Minimum and AlgebraicProduct)");

        // Operators that the rules of a block do not use need not agree; the one that is used wins.
        Assert.Same(TNorm.AlgebraicProduct, FllFormat.Read(model).Conjunction);
    }

    [Fact]
    public void Kinds_cannot_be_mixed()
    {
        var mixedOutputs = string.Join("\n", Base.Take(10)) + """

            OutputVariable: z
              range: 0 1
              defuzzifier: WeightedSum
              term: one Constant 1
            """ + "\n" + string.Join("\n", Base.Skip(10));
        ModelAssert.Error(() => FllFormat.Read(mixedOutputs), 11, "output variable 'z' is Takagi-Sugeno (Constant/Linear terms with a weighted defuzzifier), but output variable 'y' (line 5) is Mamdani (integral defuzzifier); a Lotfi system has a single kind");

        var tsukamotoAndSugeno = """
            InputVariable: x
              range: 0 1
              term: t Ramp 0 1
            OutputVariable: a
              range: 0 1
              defuzzifier: WeightedAverage
              term: r Ramp 0 1
            OutputVariable: b
              range: 0 1
              defuzzifier: WeightedAverage
              term: c Constant 1
            RuleBlock:
              rule: if x is t then a is r and b is c
            """;
        ModelAssert.Error(() => FllFormat.Read(tsukamotoAndSugeno), 8, "output variable 'b' is Takagi-Sugeno", "output variable 'a' (line 4) is Tsukamoto (monotonic terms with a weighted defuzzifier)");
    }

    [Theory]
    [InlineData("WeightedAverage", "  term: c Constant 1\n  term: r Ramp 0 1", 8, "output variable 'y' mixes Takagi-Sugeno terms ('c' is Constant) with other terms ('r' is Ramp)")]
    [InlineData("WeightedAverage TakagiSugeno", "  term: r Ramp 0 1", 7, "term 'r' (Ramp) is not a Takagi-Sugeno consequent, but output variable 'y' uses 'WeightedAverage TakagiSugeno'")]
    [InlineData("WeightedSum Tsukamoto", "  term: c Constant 1", 7, "term 'c' (Constant) is not monotonic, but output variable 'y' uses WeightedSum")]
    [InlineData("WeightedSum", "  term: c Linear 1 2 3", 7, "term 'c': Linear needs one coefficient per input variable (1) and an optional constant, but has 3 parameter(s)")]
    [InlineData("WeightedSum\n  # lotfi: integration Auto", "  term: c Constant 1", 7, "the Lotfi directive 'integration' applies to integral defuzzifiers, but output variable 'y' uses WeightedSum")]
    public void Weighted_outputs_need_consistent_consequents(string defuzzifier, string terms, int line, string fragment)
    {
        var model = $"""
            InputVariable: x
              range: 0 1
              term: t Ramp 0 1
            OutputVariable: y
              range: 0 1
              defuzzifier: {defuzzifier}
            {terms}
            RuleBlock:
              rule: if x is t then y is {(terms.Contains("term: c", StringComparison.Ordinal) ? "c" : "r")}
            """;
        ModelAssert.Error(() => FllFormat.Read(model), line, fragment);
    }

    [Fact]
    public void A_weighted_defuzzifier_in_a_Mamdani_system_is_reported()
    {
        var model = string.Join("\n", Base.Take(10)) + """

            OutputVariable: z
              range: 0 1
              aggregation: Maximum
              defuzzifier: WeightedSum
            """ + "\n" + string.Join("\n", Base.Skip(10));
        ModelAssert.Error(() => FllFormat.Read(model), 14, "output variable 'z' uses WeightedSum in a Mamdani system");
    }
}
