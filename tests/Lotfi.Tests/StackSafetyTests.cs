using System.Text;
using Lotfi.IO;
using static Lotfi.RuleBuilder;

namespace Lotfi.Tests;

/// <summary>
/// Long and deeply nested rules: parenthesis nesting is capped at <see cref="Expression.MaxNesting"/>, and flat
/// <c>and</c>/<c>or</c> chains of any length are parsed, resolved, compiled, evaluated, written and read without
/// recursion proportional to their length (these tests run on the default test-runner stack).
/// </summary>
public class StackSafetyTests
{
    private const int LongChain = 100_000;

    /// <summary>A norm that is neither associative nor commutative, so only the left fold gives the expected bits.</summary>
    private sealed class Skewed() : TNorm("Skewed")
    {
        public override double Compute(double a, double b) => (0.75 * a) + (0.25 * b * b);
    }

    private static FuzzySystemBuilder Builder(TNorm? conjunction = null) =>
        FuzzySystem.Mamdani()
            .And(conjunction ?? TNorm.Minimum)
            .Input("x", 0, 1, v => v.Ramp("a", 0, 1).Ramp("b", 1, 0))
            .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1));

    private static string Chain(int count, string connective)
    {
        var text = new StringBuilder("if x is a");
        for (var i = 1; i < count; i++)
        {
            text.Append(' ').Append(connective).Append(i % 2 == 0 ? " x is a" : " x is b");
        }

        return text.Append(" then y is t").ToString();
    }

    private static string Nested(int depth) =>
        "if " + new string('(', depth) + "x is a" + new string(')', depth) + " then y is t";

    /// <summary><c>x is a and (x is b and (x is a and …))</c>: every level needs parentheses in canonical text.</summary>
    private static string RightNested(int depth)
    {
        var text = new StringBuilder("if x is a");
        for (var i = 0; i < depth; i++)
        {
            text.Append(" and (x is b");
        }

        text.Append(" and x is a").Append(')', depth);
        return text.Append(" then y is t").ToString();
    }

    [Fact]
    public void Parentheses_NestedBeyondTheCap_AreASyntaxErrorAtTheOffendingParenthesis()
    {
        Assert.Equal(64, Expression.MaxNesting);
        Assert.Equal(0.25, Builder().Rule(Nested(Expression.MaxNesting)).Build().Explain([0.25]).Rules[0].AntecedentDegree);

        var error = Assert.Throws<RuleSyntaxException>(() => Builder().Rule(Nested(Expression.MaxNesting + 1)));
        Assert.Equal(1, error.Line);
        Assert.Equal(4 + Expression.MaxNesting, error.Column);
        Assert.StartsWith($"Rule 1, column {4 + Expression.MaxNesting}: parentheses are nested more than 64 levels deep", error.Message, StringComparison.Ordinal);

        // The depth that crashed the parser before the cap was introduced.
        var deep = Assert.Throws<RuleSyntaxException>(() => Builder().Rules(Nested(2000)));
        Assert.Equal(4 + Expression.MaxNesting, deep.Column);
    }

    [Fact]
    public void Parentheses_NestedBeyondTheCap_InAnFllFile_AreAFormatErrorOnThatLine()
    {
        var fll = Builder().Rule("if x is a then y is t").Build().ToFll().Replace("rule: if x is a then y is t", "rule: " + Nested(2000), StringComparison.Ordinal);
        var line = Array.FindIndex(fll.Split('\n'), l => l.Contains("rule:", StringComparison.Ordinal)) + 1;
        var error = Assert.Throws<FuzzyFormatException>(() => FllFormat.Read(fll));
        Assert.Equal(line, error.Line);
        Assert.Contains("parentheses are nested more than 64 levels deep", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TypedExpressions_NestedBeyondTheCap_AreRejected()
    {
        Expression expression = Is("x", "a");
        for (var i = 1; i <= Expression.MaxNesting + 1; i++)
        {
            expression = Is("x", "b") & expression;
        }

        // Is & (Is & (… & Is)): the innermost conjunction needs no parentheses, every enclosing one does.
        Assert.Equal(Expression.MaxNesting, expression.ToString().Count(c => c == '('));
        var error = Assert.Throws<FuzzyDefinitionException>(() => Is("x", "b") & expression);
        Assert.Contains("65 levels", error.Message, StringComparison.Ordinal);
        Assert.Contains("at most 64", error.Message, StringComparison.Ordinal);
        Assert.Throws<FuzzyDefinitionException>(() => new OrExpression(Is("x", "b"), new OrExpression(Is("x", "b"), expression)));

        // At the cap the canonical text parses back to the same rule.
        var system = Builder().Rule(When(expression).Then("y", "t")).Build();
        Assert.Equal(system.Rules[0].Text, Builder().Rule(system.Rules[0].Text).Build().Rules[0].Text);
    }

    [Fact]
    public void CanonicalTextAtTheCap_RoundTripsThroughTextAndFll()
    {
        var system = Builder(new Skewed()).Rule(RightNested(Expression.MaxNesting)).Build();
        var text = system.Rules[0].Text;
        Assert.Contains(new string(')', Expression.MaxNesting), text, StringComparison.Ordinal);
        Assert.Equal(text, Builder(new Skewed()).Rule(text).Build().Rules[0].Text);

        // Skewed is not built in, so the .fll round trip uses the minimum.
        var minimum = Builder().Rule(RightNested(Expression.MaxNesting)).Build();
        var read = FllFormat.Read(minimum.ToFll(), new FllReadOptions { Integration = Integration.Auto });
        Assert.Equal(minimum.Rules[0].Text, read.Rules[0].Text);
        Assert.Equal(minimum.Evaluate([0.3]).Value, read.Evaluate([0.3]).Value);
    }

    [Fact]
    public void LongTextChains_BuildEvaluateAndKeepTheLeftFold()
    {
        foreach (var connective in new[] { "and", "or" })
        {
            var system = Builder(new Skewed()).Or(SNorm.AlgebraicSum).Rule(Chain(LongChain, connective)).Build();
            foreach (var x in new[] { 0.2, 0.7 })
            {
                var (a, b) = (x, 1 - x);
                var expected = a;
                for (var i = 1; i < LongChain; i++)
                {
                    var next = i % 2 == 0 ? a : b;
                    expected = connective == "and" ? (0.75 * expected) + (0.25 * next * next) : expected + next - (expected * next);
                }

                Assert.Equal(expected, system.Explain([x]).Rules[0].AntecedentDegree);
            }

            Assert.Equal(Chain(LongChain, connective), system.Rules[0].Text);
            Assert.Equal(LongChain, system.Rules[0].Antecedent.Propositions().Count());
        }
    }

    [Fact]
    public void LongTypedChains_BuildAndEvaluate()
    {
        Expression and = Is("x", "a"), or = Is("x", "a");
        for (var i = 1; i < LongChain; i++)
        {
            var next = Is("x", i % 2 == 0 ? "a" : "b");
            and &= next;
            or |= next;
        }

        var system = Builder(new Skewed())
            .Output("z", 0, 1, v => v.Triangle("t", 0, 0.5, 1))
            .Rule(When(and).Then("y", "t"))
            .Rule(When(or).Then("z", "t"))
            .Build();
        Assert.Equal(Chain(LongChain, "and"), system.Rules[0].Text);
        Assert.Equal(Chain(LongChain, "or").Replace("y is t", "z is t", StringComparison.Ordinal), system.Rules[1].Text);
        Assert.Equal(Chain(LongChain, "and").Substring(3, Chain(LongChain, "and").Length - 15), and.ToString());
        var text = Builder(new Skewed()).Output("z", 0, 1, v => v.Triangle("t", 0, 0.5, 1)).Rule(system.Rules[0].Text).Rule(system.Rules[1].Text).Build();
        Assert.Equal(text.Evaluate([0.3]).Values.ToArray(), system.Evaluate([0.3]).Values.ToArray());

        // Unknown names in long typed rules are reported without rendering the rule up front.
        var unknown = Assert.Throws<FuzzyDefinitionException>(() => Builder().Rule(When(and & Is("x", "c")).Then("y", "t")).Build());
        Assert.StartsWith("Rule 1 ('if x is a and x is b", unknown.Message, StringComparison.Ordinal);
        Assert.Contains("unknown term 'c' for variable 'x'", unknown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LongChains_RoundTripThroughFll()
    {
        var system = Builder().Or(SNorm.Maximum).Rule(Chain(LongChain, "and")).Rule(Chain(LongChain, "or")).Build();
        var read = FllFormat.Read(system.ToFll(), new FllReadOptions { Integration = Integration.Auto });
        Assert.Equal(system.Rules.Select(r => r.Text), read.Rules.Select(r => r.Text));
        Assert.Equal(system.Evaluate([0.3]).Value, read.Evaluate([0.3]).Value);
    }

    [Fact]
    public void LongFisRuleLines_RoundTrip()
    {
        const int inputs = 3000;
        var builder = FuzzySystem.Mamdani().And(TNorm.AlgebraicProduct);
        for (var i = 0; i < inputs; i++)
        {
            builder.Input($"x{i}", 0, 1, v => v.Ramp("hi", 0, 1).Ramp("lo", 1, 0));
        }

        builder.Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1));
        builder.Rule("if " + string.Join(" and ", Enumerable.Range(0, inputs).Select(i => $"x{i} is {(i % 3 == 0 ? "lo" : "hi")}")) + " then y is t");
        var system = builder.Build();

        var read = FisFormat.Read(system.ToFis(), new FisReadOptions { Integration = Integration.Auto });
        Assert.Equal(system.Rules[0].Text, read.Rules[0].Text);
        var point = Enumerable.Range(0, inputs).Select(i => i % 3 == 0 ? 0.01 + (0.01 * ((i * 7) % 11) / 11.0) : 0.99 - (0.01 * ((i * 7) % 11) / 11.0)).ToArray();
        Assert.False(system.Explain(point).Outputs[0].IsDefault);
        Assert.Equal(system.Evaluate(point).Value, read.Evaluate(point).Value);
    }
}
