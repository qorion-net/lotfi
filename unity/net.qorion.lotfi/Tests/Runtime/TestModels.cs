using System;
using NUnit.Framework;

namespace Lotfi.Unity.Tests
{
    /// <summary>
    /// Models shared by the package tests, with the values the .NET build of Lotfi computes for them. The tipper is the
    /// quick start of the repository README, written by <c>FllFormat.Write</c> and <c>FisFormat.Write</c> without
    /// integration directives, so that "As Written" samples like FuzzyLite (Midpoint 100) and MATLAB (Riemann 101).
    /// </summary>
    public static class TestModels
    {
        /// <summary>The README quick start as FuzzyLite Language.</summary>
        public const string TipperFll =
            "Engine: tipper\n" +
            "InputVariable: service\n" +
            "  enabled: true\n" +
            "  range: 0 10\n" +
            "  lock-range: true\n" +
            "  term: poor Gaussian 0 1.5\n" +
            "  term: good Gaussian 5 1.5\n" +
            "  term: excellent Gaussian 10 1.5\n" +
            "InputVariable: food\n" +
            "  enabled: true\n" +
            "  range: 0 10\n" +
            "  lock-range: true\n" +
            "  term: rancid Trapezoid 0 0 1 3\n" +
            "  term: delicious Trapezoid 7 9 10 10\n" +
            "OutputVariable: tip\n" +
            "  enabled: true\n" +
            "  range: 0 30\n" +
            "  lock-range: false\n" +
            "  aggregation: Maximum\n" +
            "  defuzzifier: Centroid 100\n" +
            "  default: 15\n" +
            "  lock-previous: false\n" +
            "  term: cheap Triangle 0 5 10\n" +
            "  term: average Triangle 10 15 20\n" +
            "  term: generous Triangle 20 25 30\n" +
            "RuleBlock: mamdani\n" +
            "  enabled: true\n" +
            "  conjunction: Minimum\n" +
            "  disjunction: Maximum\n" +
            "  implication: Minimum\n" +
            "  activation: General\n" +
            "  rule: if service is poor or food is rancid then tip is cheap\n" +
            "  rule: if service is good then tip is average\n" +
            "  rule: if service is excellent or food is delicious then tip is generous\n";

        /// <summary>The README quick start as a MATLAB Fuzzy Logic Toolbox file.</summary>
        public const string TipperFis =
            "[System]\n" +
            "Name='tipper'\n" +
            "Type='mamdani'\n" +
            "Version=2.0\n" +
            "NumInputs=2\n" +
            "NumOutputs=1\n" +
            "NumRules=3\n" +
            "AndMethod='min'\n" +
            "OrMethod='max'\n" +
            "ImpMethod='min'\n" +
            "AggMethod='max'\n" +
            "DefuzzMethod='centroid'\n" +
            "\n" +
            "[Input1]\n" +
            "Name='service'\n" +
            "Range=[0 10]\n" +
            "NumMFs=3\n" +
            "MF1='poor':'gaussmf',[1.5 0]\n" +
            "MF2='good':'gaussmf',[1.5 5]\n" +
            "MF3='excellent':'gaussmf',[1.5 10]\n" +
            "\n" +
            "[Input2]\n" +
            "Name='food'\n" +
            "Range=[0 10]\n" +
            "NumMFs=2\n" +
            "MF1='rancid':'trapmf',[0 0 1 3]\n" +
            "MF2='delicious':'trapmf',[7 9 10 10]\n" +
            "\n" +
            "[Output1]\n" +
            "Name='tip'\n" +
            "Range=[0 30]\n" +
            "NumMFs=3\n" +
            "MF1='cheap':'trimf',[0 5 10]\n" +
            "MF2='average':'trimf',[10 15 20]\n" +
            "MF3='generous':'trimf',[20 25 30]\n" +
            "\n" +
            "[Rules]\n" +
            "1 1, 1 (1) : 2\n" +
            "2 0, 2 (1) : 1\n" +
            "3 2, 3 (1) : 2\n";

        /// <summary>The tipper with a misspelt term in its third rule (line 34).</summary>
        public const string TipperFllWithTypo =
            "Engine: tipper\n" +
            "InputVariable: service\n" +
            "  enabled: true\n" +
            "  range: 0 10\n" +
            "  lock-range: true\n" +
            "  term: poor Gaussian 0 1.5\n" +
            "  term: good Gaussian 5 1.5\n" +
            "  term: excellent Gaussian 10 1.5\n" +
            "InputVariable: food\n" +
            "  enabled: true\n" +
            "  range: 0 10\n" +
            "  lock-range: true\n" +
            "  term: rancid Trapezoid 0 0 1 3\n" +
            "  term: delicious Trapezoid 7 9 10 10\n" +
            "OutputVariable: tip\n" +
            "  enabled: true\n" +
            "  range: 0 30\n" +
            "  lock-range: false\n" +
            "  aggregation: Maximum\n" +
            "  defuzzifier: Centroid 100\n" +
            "  default: 15\n" +
            "  lock-previous: false\n" +
            "  term: cheap Triangle 0 5 10\n" +
            "  term: average Triangle 10 15 20\n" +
            "  term: generous Triangle 20 25 30\n" +
            "RuleBlock: mamdani\n" +
            "  enabled: true\n" +
            "  conjunction: Minimum\n" +
            "  disjunction: Maximum\n" +
            "  implication: Minimum\n" +
            "  activation: General\n" +
            "  rule: if service is poor or food is rancid then tip is cheap\n" +
            "  rule: if service is good then tip is average\n" +
            "  rule: if service is excelent or food is delicious then tip is generous\n";

        /// <summary>The line of the misspelt term in <see cref="TipperFllWithTypo"/>.</summary>
        public const int TipperTypoLine = 34;

        /// <summary>The message the core gives for <see cref="TipperFllWithTypo"/>: the problem, the rule and a caret under the term.</summary>
        public static readonly string TipperTypoMessage =
            "Line 34: Rule 3, column 15: unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?" + Environment.NewLine +
            "    if service is excelent or food is delicious then tip is generous" + Environment.NewLine +
            "                  ^^^^^^^^";

        /// <summary>The tipper with a rule that refers to the third membership function of 'food', which has two (line 40).</summary>
        public static readonly string TipperFisWithBadRule = TipperFis.Replace("3 2, 3 (1) : 2", "3 4, 3 (1) : 2");

        /// <summary>The message the core gives for <see cref="TipperFisWithBadRule"/>.</summary>
        public const string TipperFisBadRuleMessage = "Line 40: the index 4 refers to MF4, but 'food' has 2 membership function(s).";

        /// <summary>Service 3 and food 8, integrated exactly (<c>Auto</c> or <c>Exact</c>; the README's 18.0059).</summary>
        public const double TipperExact = 18.005890519277806;

        /// <summary>Service 7.5 and food 2, integrated exactly.</summary>
        public const double TipperExactSecondCase = 13.068630117548885;

        /// <summary>Service 3 and food 8 from <see cref="TipperFll"/> as written: FuzzyLite's 100 midpoint samples.</summary>
        public const double TipperFllAsWritten = 18.0069824498844;

        /// <summary>Service 3 and food 8 from <see cref="TipperFis"/> as written: MATLAB's 101 points.</summary>
        public const double TipperFisAsWritten = 18.00593096216777;

        /// <summary>The template model of a new <see cref="FuzzySystemAsset"/> at distance 4.5.</summary>
        public const double GuardAtFourAndAHalf = 0.7861538461538462;

        /// <summary>A Takagi-Sugeno model with a constant and a linear consequent (weighted average).</summary>
        public const string SugenoFll =
            "Engine: sugeno\n" +
            "InputVariable: x\n" +
            "  enabled: true\n" +
            "  range: 0 10\n" +
            "  lock-range: true\n" +
            "  term: low Triangle 0 0 10\n" +
            "  term: high Triangle 0 10 10\n" +
            "OutputVariable: y\n" +
            "  enabled: true\n" +
            "  range: 0 100\n" +
            "  lock-range: false\n" +
            "  aggregation: none\n" +
            "  defuzzifier: WeightedAverage\n" +
            "  default: nan\n" +
            "  lock-previous: false\n" +
            "  term: flat Constant 10\n" +
            "  term: rising Linear 3 5\n" +
            "RuleBlock: sugeno\n" +
            "  enabled: true\n" +
            "  conjunction: none\n" +
            "  disjunction: none\n" +
            "  implication: none\n" +
            "  activation: General\n" +
            "  rule: if x is low then y is flat\n" +
            "  rule: if x is high then y is rising\n";

        /// <summary>
        /// Asserts that a value matches one computed by the .NET build within 1e-12 relative: the smooth terms evaluate
        /// <c>exp</c>, whose last bit may differ between runtimes; piecewise-linear arithmetic is identical anyway.
        /// </summary>
        /// <param name="expected">The value from .NET.</param>
        /// <param name="actual">The value computed here.</param>
        public static void AssertClose(double expected, double actual)
        {
            var bound = 1e-12 * Math.Max(1.0, Math.Abs(expected));
            Assert.That(Math.Abs(actual - expected), Is.LessThanOrEqualTo(bound), FormattableString.Invariant($"expected {expected:R}, got {actual:R}"));
        }
    }
}
