using Lotfi.IO;

namespace Lotfi.Tests.IO;

public class FisErrorTests
{
    /// <summary>A valid Mamdani system; tests replace or insert lines at known line numbers.</summary>
    private static readonly string[] Base =
    [
        "[System]",                          // 1
        "Name='base'",                       // 2
        "Type='mamdani'",                    // 3
        "NumInputs=2",                       // 4
        "NumOutputs=1",                      // 5
        "NumRules=2",                        // 6
        "AndMethod='min'",                   // 7
        "OrMethod='max'",                    // 8
        "ImpMethod='min'",                   // 9
        "AggMethod='max'",                   // 10
        "DefuzzMethod='centroid'",           // 11
        "",                                  // 12
        "[Input1]",                          // 13
        "Name='x'",                          // 14
        "Range=[0 10]",                      // 15
        "NumMFs=2",                          // 16
        "MF1='low':'trimf',[0 0 6]",         // 17
        "MF2='high':'trimf',[4 10 10]",      // 18
        "",                                  // 19
        "[Input2]",                          // 20
        "Name='z'",                          // 21
        "Range=[0 1]",                       // 22
        "NumMFs=1",                          // 23
        "MF1='any':'trimf',[0 1 1]",         // 24
        "",                                  // 25
        "[Output1]",                         // 26
        "Name='y'",                          // 27
        "Range=[0 1]",                       // 28
        "NumMFs=2",                          // 29
        "MF1='small':'trimf',[0 0 0.6]",     // 30
        "MF2='large':'trimf',[0.4 1 1]",     // 31
        "",                                  // 32
        "[Rules]",                           // 33
        "1 0, 1 (1) : 1",                    // 34
        "2 1, 2 (1) : 1",                    // 35
    ];

    [Fact]
    public void The_base_model_is_valid() => Assert.Equal(2, FisFormat.Read(string.Join("\n", Base)).Rules.Count);

    [Theory]
    // Structure
    [InlineData(1, "Name='early'", true, 1, "expected the [System] section, but found 'Name='early''")]
    [InlineData(13, "[Input1", false, 13, "expected a section header such as '[System]'")]
    [InlineData(13, "[Inputs]", false, 13, "unknown section [Inputs]; expected [System], [Input<n>], [Output<n>] or [Rules]")]
    [InlineData(20, "[Input1]", false, 20, "the section [Input1] appears twice (first on line 13)")]
    [InlineData(4, "NumInputs=3", false, 1, "the [Input3] section is missing (the system declares 3 inputs)")]
    [InlineData(4, "NumInputs=1", false, 20, "unexpected section [Input2]: the system declares 1 inputs (NumInputs)")]
    [InlineData(4, "NumInputs=two", false, 4, "NumInputs must be a non-negative integer, but is 'two'")]
    [InlineData(2, "Colour='red'", true, 2, "unknown key 'Colour' in [System]")]
    [InlineData(2, "Name", false, 2, "expected 'Key=value' in [System], but found 'Name'")]
    [InlineData(2, "Name='unterminated", false, 2, "value: unterminated string in ''unterminated'")]
    [InlineData(2, "Name='a' 'b'", false, 2, "unexpected text ''b'' after the value")]
    // System settings
    [InlineData(3, "Type='mamdanitype2'", false, 3, "the FIS type 'mamdanitype2' is not supported; Lotfi reads 'mamdani' and 'sugeno' (type-1) systems")]
    [InlineData(7, "AndMethod='myand'", false, 7, "AndMethod 'myand' is not supported (custom MATLAB functions cannot be imported); expected 'min', 'prod'")]
    [InlineData(8, "OrMethod='myor'", false, 8, "OrMethod 'myor' is not supported")]
    [InlineData(9, "ImpMethod='max'", false, 9, "ImpMethod 'max' is not supported")]
    [InlineData(10, "AggMethod='min'", false, 10, "AggMethod 'min' is not supported")]
    [InlineData(11, "DefuzzMethod='wtaver'", false, 11, "DefuzzMethod 'wtaver' is for Sugeno systems; Mamdani systems use centroid, bisector, mom, som or lom")]
    [InlineData(11, "DefuzzMethod='mydefuzz'", false, 11, "DefuzzMethod 'mydefuzz' is not supported (custom MATLAB functions cannot be imported)")]
    // Variables
    [InlineData(15, "Colour='red'", true, 15, "unknown key 'Colour' in [Input1]")]
    [InlineData(14, "", false, 13, "[Input1] has no Name")]
    [InlineData(15, "", false, 13, "[Input1] needs 'Range=[min max]'")]
    [InlineData(15, "Range=[0 5 10]", false, 15, "[Input1] needs 'Range=[min max]'")]
    [InlineData(15, "Range=[10 0]", false, 15, "the range of [Input1] must be finite with min < max, but is [10 0]")]
    [InlineData(15, "Range=0 10", false, 15, "Range: expected a vector such as [0 10], but found '0 10'")]
    [InlineData(15, "Range=[0 1,5]", false, 15, "[Input1] needs 'Range=[min max]'")]
    [InlineData(15, "Range=[0 ten]", false, 15, "Range: 'ten' is not a number")]
    [InlineData(16, "NumMFs=3", false, 13, "[Input1] declares NumMFs=3 but has no MF3")]
    [InlineData(16, "NumMFs=1", false, 18, "MF2 exceeds NumMFs=1 in [Input1]")]
    [InlineData(18, "MF2='x' 'trimf',[4 10 10]", false, 18, "MF2: expected ':' in")]
    // Membership functions
    [InlineData(17, "MF1='low':'mymf',[0 0 6]", false, 17, "MF1 'low': unknown membership function type 'mymf' (custom MATLAB functions cannot be imported); expected 'trimf'")]
    [InlineData(17, "MF1='low':'trimf',[0 6]", false, 17, "MF1 'low': trimf needs 3 parameters, but has 2")]
    [InlineData(17, "MF1='low':'trimf',[0 Inf 6]", false, 17, "MF1 'low': trimf parameters must be finite numbers, but are [0 inf 6]")]
    [InlineData(17, "MF1='low':'trimf',[0 nan 6]", false, 17, "trimf parameters must be finite numbers")]
    [InlineData(17, "MF1='low':'trimf',[6 0 0]", false, 17, "MF1 'low': trimf [6 0 0] is invalid: Triangle requires a ≤ b ≤ c")]
    [InlineData(17, "MF1='low':'gaussmf',[-1 0]", false, 17, "gaussmf [-1 0] is invalid: Gaussian requires a finite, positive sigma")]
    [InlineData(17, "MF1='low':'smf',[5 5]", false, 17, "MF1 'low': smf needs its first parameter below the second ([5 5 ...])")]
    [InlineData(17, "MF1='low':'pimf',[2 2 4 6]", false, 17, "pimf needs its first parameter below the second")]
    [InlineData(17, "MF1='low':'linsmf',[8 2]", false, 17, "linsmf needs its first parameter below the second")]
    [InlineData(17, "MF1='low':'linzmf',[2 2]", false, 17, "linzmf needs its first parameter below the second")]
    [InlineData(17, "MF1='low':'zmf',[8 2]", false, 17, "MF1 'low': zmf needs a ≤ b, but is [8 2]")]
    [InlineData(17, "MF1='low':'constant',[1]", false, 17, "MF1 'low': 'constant' membership functions are Sugeno consequents and cannot be used in an input")]
    [InlineData(30, "MF1='small':'linear',[1 2 3]", false, 30, "'linear' membership functions are Sugeno consequents and cannot be used in a Mamdani output")]
    [InlineData(17, "MF1='low':'trimf',[0 0 6]", false, -1, "")]
    // Rules
    [InlineData(34, "1 0, 1 1 : 1", false, 34, "expected a rule such as '1 2, 1 (1) : 1'")]
    [InlineData(34, "1 0, 1 (1) 1", false, 34, "expected a rule such as")]
    [InlineData(34, "1 0, 1 (1) x : 1", false, 34, "expected a rule such as")]
    [InlineData(34, "1, 1 (1) : 1", false, 34, "expected 2 antecedent and 1 consequent indices, but found '1, 1'")]
    [InlineData(34, "1 0 1, 1 (1) : 1", false, 34, "expected 2 antecedent and 1 consequent indices")]
    [InlineData(34, "1, 0 1 (1) : 1", false, 34, "expected 2 antecedent and 1 consequent indices")]
    [InlineData(34, "3 0, 1 (1) : 1", false, 34, "the index 3 refers to MF3, but 'x' has 2 membership function(s)")]
    [InlineData(34, "-3 0, 1 (1) : 1", false, 34, "the index -3 refers to MF3")]
    [InlineData(34, "1.2 0, 1 (1) : 1", false, 34, "the index '1.2' has a fractional part, which encodes a hedge in some tools; hedges in .fis rules are not supported")]
    [InlineData(34, "a 0, 1 (1) : 1", false, 34, "'a' is not a membership function index")]
    [InlineData(34, "1 0, -1 (1) : 1", false, 34, "negated consequents (-1 for output 'y') are not supported")]
    [InlineData(34, "0 0, 1 (1) : 1", false, 34, "the rule has no antecedent (every input index is 0)")]
    [InlineData(34, "1 0, 0 (1) : 1", false, 34, "the rule has no consequent (every output index is 0)")]
    [InlineData(34, "1 0, 1 (1.5) : 1", false, 34, "the rule weight must be a number in [0, 1], but is '1.5'")]
    [InlineData(34, "1 0, 1 (0,5) : 1", false, 34, "the rule weight must be a number in [0, 1], but is '0,5'")]
    [InlineData(34, "1 0, 1 (1) : 3", false, 34, "the rule connective must be 1 (and) or 2 (or), but is '3'")]
    [InlineData(6, "NumRules=3", false, 6, "NumRules is 3, but the [Rules] section has 2 rule(s)")]
    // Directives
    [InlineData(2, "% lotfi: integration Auto", true, 2, "Lotfi directives must appear inside an [Input] or [Output] section")]
    [InlineData(35, "% lotfi: integration Auto", true, 35, "Lotfi directives must appear inside an [Input] or [Output] section")]
    [InlineData(15, "% lotfi: integration Auto", true, 15, "the Lotfi directive 'integration' is not valid in [Input1] (an input accepts 'out-of-range'")]
    [InlineData(28, "% lotfi: out-of-range Allow", true, 28, "the Lotfi directive 'out-of-range' is not valid in [Output1]")]
    [InlineData(28, "% lotfi: default", true, 28, "invalid Lotfi directive 'default': expected 'default <number>'")]
    [InlineData(28, "% lotfi: clamp-to-range maybe", true, 28, "expected 'clamp-to-range true' or 'clamp-to-range false'")]
    [InlineData(28, "# lotfi: integration Riemann 0", true, 28, "invalid integration in Lotfi directive")]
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
            Assert.NotNull(FisFormat.Read(model)); // control case
            return;
        }

        ModelAssert.Error(() => FisFormat.Read(model), expectedLine, fragment);
    }

    [Fact]
    public void A_type_2_system_is_reported_by_its_type()
    {
        var lines = Base.ToList();
        lines[2] = "Type='mamdanitype2'";
        lines.Insert(11, "TypeReductionMethod='karnikmendel'");
        lines[17] = "MF1='low':'trimf',[0 0 6],[0 0 6 0.5]";
        ModelAssert.Error(() => FisFormat.Read(string.Join("\n", lines)), 3, "the FIS type 'mamdanitype2' is not supported");
    }

    /// <summary>
    /// Regression: MATLAB R2026b's writeFIS stores a type-2 system with Type='mamdani' (or 'sugeno'), Version=3.0, a
    /// TypeReductionMethod key and the lower membership function's scale and lag after each parameter vector. The reader
    /// reported only "unknown key 'TypeReductionMethod'"; it now says that the system is type-2.
    /// </summary>
    [Fact]
    public void A_type_2_system_written_by_MATLAB_is_reported_as_type_2()
    {
        var lines = Base.ToList();
        lines.Insert(3, "Version=3.0");
        lines.Insert(12, "TypeReductionMethod='karnikmendel'");
        lines[18] = "MF1='low':'trimf',[0 0 6],[1],[0.2 0.2]";
        ModelAssert.Error(() => FisFormat.Read(string.Join("\n", lines)), 13, "this is a type-2 fuzzy system (TypeReductionMethod='karnikmendel'); Lotfi reads type-1 'mamdani' and 'sugeno' systems only.");

        // Without the key, the first membership function with a lower function is reported.
        lines.RemoveAt(12);
        ModelAssert.Error(() => FisFormat.Read(string.Join("\n", lines)), 18, "MF1 'low': unexpected ',[1],[0.2 0.2]' after the parameter vector; type-2 membership functions (lower scale and lag) are not supported.");
    }

    [Fact]
    public void A_file_without_a_System_section_is_rejected()
    {
        var error = ModelAssert.Error(() => FisFormat.Read(string.Empty), 0, "The file has no [System] section; is it a MATLAB .fis file?");
        Assert.Equal(0, error.Line);
    }

    [Theory]
    [InlineData(11, "DefuzzMethod='centroid'", 11, "DefuzzMethod 'centroid' is for Mamdani systems; Sugeno systems use wtaver or wtsum")]
    [InlineData(30, "MF1='small':'trimf',[0 0 0.6]", 30, "MF1 'small': Sugeno outputs need 'constant' or 'linear' membership functions, but this is 'trimf'")]
    [InlineData(31, "MF2='large':'linear',[1 2]", 31, "MF2 'large': linear needs 3 parameters (one coefficient per input and a constant), but has 2")]
    [InlineData(28, "Range=[0 1]\n% lotfi: integration Auto", 29, "the Lotfi directive 'integration' applies to Mamdani outputs, but [Output1] belongs to a Sugeno system")]
    public void Sugeno_specific_problems_are_reported(int at, string replacement, int line, string fragment)
    {
        var lines = Base.ToArray();
        lines[2] = "Type='sugeno'";
        lines[10] = "DefuzzMethod='wtaver'";
        lines[29] = "MF1='small':'constant',[0]";
        lines[30] = "MF2='large':'linear',[1 2 3]";
        Assert.NotNull(FisFormat.Read(string.Join("\n", lines)));

        lines[at - 1] = replacement;
        ModelAssert.Error(() => FisFormat.Read(string.Join("\n", lines)), line, fragment);
    }

    [Fact]
    public void Build_problems_are_reported_without_a_line()
    {
        var lines = Base.ToList();
        lines.RemoveRange(33, 2);
        lines[5] = "NumRules=0";
        var error = ModelAssert.Error(() => FisFormat.Read(string.Join("\n", lines)), 0, "The model is invalid: The system has no rules");
        Assert.IsType<FuzzyDefinitionException>(error.InnerException);
    }
}
