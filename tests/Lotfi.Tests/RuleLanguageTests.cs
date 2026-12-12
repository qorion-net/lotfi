using static Lotfi.RuleBuilder;

namespace Lotfi.Tests;

public class RuleLanguageTests
{
    private static FuzzySystemBuilder Builder() =>
        FuzzySystem.Mamdani()
            .Input("service", 0, 10, v => v
                .Gaussian("poor", 0, 1.5)
                .Gaussian("good", 5, 1.5)
                .Gaussian("excellent", 10, 1.5))
            .Input("food", 0, 10, v => v
                .Trapezoid("rancid", 0, 0, 1, 3)
                .Trapezoid("delicious", 7, 9, 10, 10))
            .Output("tip", 0, 30, v => v
                .Triangle("cheap", 0, 5, 10)
                .Triangle("average", 10, 15, 20)
                .Triangle("generous", 20, 25, 30));

    private static Rule Parse(string text) => Builder().Rule(text).Build().Rules[0];

    [Theory]
    [InlineData("if service is poor then tip is cheap", "if service is poor then tip is cheap")]
    [InlineData("IF service IS poor THEN tip IS cheap WITH 0.5", "if service is poor then tip is cheap with 0.5")]
    [InlineData("if service is poor or food is rancid and service is good then tip is cheap", "if service is poor or food is rancid and service is good then tip is cheap")]
    [InlineData("if (service is poor or food is rancid) and service is good then tip is cheap", "if (service is poor or food is rancid) and service is good then tip is cheap")]
    [InlineData("if ((service is poor)) then tip is cheap", "if service is poor then tip is cheap")]
    [InlineData("if service is poor and (food is rancid and service is good) then tip is cheap", "if service is poor and (food is rancid and service is good) then tip is cheap")]
    [InlineData("if service is not very poor then tip is cheap and tip is average with .25", "if service is not very poor then tip is cheap and tip is average with 0.25")]
    [InlineData("if service is extremely good or food is seldom delicious then tip is generous with 1e-1", "if service is extremely good or food is seldom delicious then tip is generous with 0.1")]
    [InlineData("if service is somewhat excellent then tip is generous with 1", "if service is somewhat excellent then tip is generous")]
    [InlineData("  if   service is poor\tthen tip is cheap   # trailing comment", "if service is poor then tip is cheap")]
    public void Parse_ProducesCanonicalText(string text, string canonical)
    {
        var rule = Parse(text);
        Assert.Equal(canonical, rule.Text);
        Assert.Equal(canonical, Parse(rule.Text).Text);
    }

    [Fact]
    public void Parse_BuildsTheExpressionTree_AndBindsAndTighterThanOr()
    {
        var rule = Parse("if service is poor or food is rancid and service is not very good then tip is cheap with 0.8");
        var or = Assert.IsType<OrExpression>(rule.Antecedent);
        var poor = Assert.IsType<Proposition>(or.Left);
        Assert.Equal(("service", "poor"), (poor.VariableName, poor.TermName));
        var and = Assert.IsType<AndExpression>(or.Right);
        var good = Assert.IsType<Proposition>(and.Right);
        Assert.Equal([Hedge.Not, Hedge.Very], good.Hedges);
        Assert.Equal(0.8, rule.Weight);
        Assert.Equal("tip is cheap", Assert.Single(rule.Consequents).ToString());
    }

    [Fact]
    public void Rules_SkipsBlankLinesAndComments_AndAcceptsUnicodeNames()
    {
        var system = FuzzySystem.Mamdani()
            .Input("obsługa", 0, 10, v => v.Triangle("słaba", 0, 0, 5).Triangle("wyśmienita", 5, 10, 10))
            .Output("napiwek", 0, 30, v => v.Triangle("mały", 0, 5, 10).Triangle("duży", 20, 25, 30))
            .Rules("""

                # comment line
                // another comment
                if obsługa is słaba then napiwek is mały   // trailing comment

                if obsługa is wyśmienita then napiwek is duży
                """)
            .Build();
        Assert.Equal(2, system.Rules.Count);
        Assert.Equal("if obsługa is wyśmienita then napiwek is duży", system.Rules[1].Text);
        Assert.InRange(system.Evaluate(("obsługa", 9.0))["napiwek"], 20, 30);
    }

    [Fact]
    public void UnknownTerm_ReportsPositionAndSuggestion()
    {
        var builder = Builder().Rule("if service is poor then tip is cheap").Rules("""
            if service is excelent then tip is generous
            """);
        var exception = Assert.Throws<RuleSyntaxException>(() => builder.Build());
        Assert.Equal(
            "Rule 2, column 15: unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?" + Environment.NewLine +
            "    if service is excelent then tip is generous" + Environment.NewLine +
            "                  ^^^^^^^^",
            exception.Message);
        Assert.Equal(1, exception.Line);
        Assert.Equal(15, exception.Column);
        Assert.Equal("excellent", exception.Suggestion);
        Assert.Equal("if service is excelent then tip is generous", exception.RuleText);
    }

    public static TheoryData<string, int, int, string, string?> Errors => new()
    {
        { "service is poor then tip is cheap", 1, 1, "a rule must start with 'if', but found 'service'", null },
        { "if servce is poor then tip is cheap", 1, 4, "unknown input variable 'servce'.", "service" },
        { "if tip is cheap then tip is cheap", 1, 4, "'tip' is an output variable", null },
        { "if service is poor then food is rancid", 1, 25, "'food' is an input variable", null },
        { "if service is poor then tipp is cheap", 1, 25, "unknown output variable 'tipp'.", "tip" },
        { "if service is poor then tip is chaep", 1, 32, "unknown term 'chaep' for variable 'tip'.", "cheap" },
        { "if service is vry poor then tip is cheap", 1, 15, "unknown hedge 'vry'.", "very" },
        { "if service is poor good then tip is cheap", 1, 20, "unexpected 'good' after 'service is poor'; expected 'and', 'or' or 'then'", null },
        { "if service is poor food is rancid then tip is cheap", 1, 20, "expected 'and', 'or' or 'then', but found 'food'", null },
        { "if service is very then tip is cheap", 1, 15, "expected a term of variable 'service' after hedge 'very'", null },
        { "if service poor then tip is cheap", 1, 12, "expected 'is' after 'service', but found 'poor'", null },
        { "if service is poor tip is cheap", 1, 20, "expected 'and', 'or' or 'then', but found 'tip'", null },
        { "if service is poor then tip is cheap with 1.5", 1, 43, "the rule weight must be a number in [0, 1]", null },
        { "if service is poor then tip is cheap with", 1, 42, "expected the rule weight", null },
        { "if service is poor then tip is very cheap", 1, 32, "hedges are not allowed in consequents", null },
        { "if (service is poor then tip is cheap", 1, 21, "expected ')', but found 'then'", null },
        { "if service is poor then tip is cheap)", 1, 37, "expected 'and', 'with' or the end of the rule, but found ')'", null },
        { "if service is poor then tip is cheap with -1", 1, 43, "unexpected character '-'", null },
        { "if service is and then tip is cheap", 1, 15, "expected a term name after 'service is', but found 'and'", null },
        { "if service is poor then", 1, 24, "expected an output variable name, but found the end of the rule", null },
    };

    [Theory]
    [MemberData(nameof(Errors))]
    public void InvalidRules_ReportLineColumnAndMessage(string text, int line, int column, string message, string? suggestion)
    {
        var exception = Assert.Throws<RuleSyntaxException>(() => Builder().Rule(text).Build());
        Assert.Equal(line, exception.Line);
        Assert.Equal(column, exception.Column);
        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
        Assert.Equal(suggestion, exception.Suggestion);
        Assert.StartsWith($"Rule 1, column {column}: ", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rule_AcceptsExactlyOneRule_SpanningLines()
    {
        var system = Builder().Rule("""
            if service is poor   # the service
               or food is rancid
            then tip is cheap
            """).Build();
        Assert.Equal("if service is poor or food is rancid then tip is cheap", system.Rules[0].Text);

        var exception = Assert.Throws<RuleSyntaxException>(() => Builder().Rule("if service is poor then tip is cheap if food is rancid then tip is cheap"));
        Assert.Contains("Rule() accepts exactly one rule", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  # nothing here")]
    [InlineData("// nothing\n\n# here either")]
    public void Rule_EmptyOrCommentOnly_IsARuleSyntaxError(string text)
    {
        var exception = Assert.Throws<RuleSyntaxException>(() => Builder().Rule("if service is poor then tip is cheap").Rule(text));
        Assert.Equal(1, exception.Line);
        Assert.Equal(1, exception.Column);
        Assert.StartsWith("Rule 2, column 1: the rule is empty: expected 'if <antecedent> then <consequent>'.", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rules_ReportTheLineInTheBlock()
    {
        var exception = Assert.Throws<RuleSyntaxException>(() => Builder().Rules("""
            if service is poor then tip is cheap
            # comment
            if service is good then tip is average with 2
            """));
        Assert.Equal(3, exception.Line);
        Assert.StartsWith("Rule 2, column 45:", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TypedRules_HaveIdenticalSemantics()
    {
        var text = Builder()
            .Rules("""
                if service is poor or food is rancid then tip is cheap with 0.8
                if service is not very good then tip is average
                if (service is excellent or food is delicious) and service is somewhat good then tip is generous
                """)
            .Build();
        var typed = Builder()
            .Rule(When(Is("service", "poor") | Is("food", "rancid")).Then("tip", "cheap").WithWeight(0.8))
            .Rule(Rule.When(Is("service", "good").Very().Not()).Then("tip", "average"))
            .Rule(When((Is("service", "excellent") | Is("food", "delicious")) & Is("service", "good").Somewhat()).Then("tip", "generous"))
            .Build();

        Assert.Equal(text.Rules.Select(r => r.Text), typed.Rules.Select(r => r.Text));
        var random = new Random(3);
        for (var i = 0; i < 200; i++)
        {
            double[] inputs = [10 * random.NextDouble(), 10 * random.NextDouble()];
            Assert.Equal(text.Evaluate(inputs).Value, typed.Evaluate(inputs).Value);
        }
    }

    [Fact]
    public void TypedRules_ReportUnknownNamesWithSuggestions()
    {
        var exception = Assert.Throws<FuzzyDefinitionException>(() =>
            Builder().Rule(When(Is("service", "excelent")).Then("tip", "generous")).Build());
        Assert.Equal("Rule 1 ('if service is excelent then tip is generous'): unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?", exception.Message);
        Assert.Throws<FuzzyDefinitionException>(() => Builder().Rule(When(Is("service", "poor"))));
        Assert.Throws<ArgumentOutOfRangeException>(() => When(Is("service", "poor")).WithWeight(1.1));
    }

    [Fact]
    public void CustomHedges_CanBeRegisteredAndUsed()
    {
        var slightly = Hedge.Create("slightly", x => Math.Pow(x, 1.2));
        var system = Builder().Hedge(slightly).Rule("if service is slightly good then tip is average").Build();
        Assert.Same(slightly, ((Proposition)system.Rules[0].Antecedent).Hedges[0]);

        var typed = Builder().Rule(When(Is("service", "good").With(slightly)).Then("tip", "average")).Build();
        Assert.Equal(system.Evaluate([4.0, 4.0]).Value, typed.Evaluate([4.0, 4.0]).Value);

        Assert.Throws<FuzzyDefinitionException>(() => Builder().Hedge(Hedge.Create("very", x => x)));
        Assert.Throws<FuzzyDefinitionException>(() => Builder().Hedge(slightly).Hedge(Hedge.Create("slightly", x => x)));
        var clash = Assert.Throws<FuzzyDefinitionException>(() =>
            FuzzySystem.Mamdani()
                .Hedge(Hedge.Create("good", x => x))
                .Input("service", 0, 10, v => v.Triangle("good", 0, 5, 10))
                .Output("tip", 0, 30, v => v.Triangle("cheap", 0, 5, 10))
                .Rule("if service is good then tip is cheap")
                .Build());
        Assert.Contains("reserved by the hedge 'good'", clash.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void KeywordsAndHedgeNames_AreReserved()
    {
        Assert.Throws<FuzzyDefinitionException>(() => FuzzySystem.Mamdani().Input("Then", 0, 1, v => { }));
        Assert.Throws<FuzzyDefinitionException>(() => FuzzySystem.Mamdani().Input("x", 0, 1, v => v.Triangle("very", 0, 0.5, 1)));
        Assert.Throws<FuzzyDefinitionException>(() => FuzzySystem.Mamdani().Input("x", 0, 1, v => v.Triangle("two words", 0, 0.5, 1)));
        Assert.Throws<FuzzyDefinitionException>(() => FuzzySystem.Mamdani().Input("1x", 0, 1, v => { }));
    }
}
