using System;
using FLS;
using FLS.MembershipFunctions;
using FLS.Rules;
using Imagibee;

namespace Lotfi.Benchmarks.Comparison;

/// <summary>
/// The same tipper-style model in each library. Only triangles and trapezoids are used (the one shape family every
/// compared library supports), with no vertical edges, so every library evaluates identical membership degrees.
/// <code>
/// service [0,10]: poor Tri(-5,0,5)   good Tri(0,5,10)   excellent Tri(5,10,15)
/// food    [0,10]: rancid Trap(-3,0,1,3)   delicious Trap(7,9,10,13)
/// tip     [0,30]: cheap Tri(0,5,10)  average Tri(10,15,20)  generous Tri(20,25,30)      (Sugeno: 5 / 15 / 25)
/// if service is poor or food is rancid then tip is cheap
/// if service is good then tip is average
/// if service is excellent or food is delicious then tip is generous
/// </code>
/// </summary>
internal static class ComparisonModels
{
    private const string Rules = """
        if service is poor or food is rancid then tip is cheap
        if service is good then tip is average
        if service is excellent or food is delicious then tip is generous
        """;

    private static FuzzySystemBuilder Inputs(FuzzySystemBuilder b) => b
        .Input("service", 0, 10, v => v
            .Triangle("poor", -5, 0, 5).Triangle("good", 0, 5, 10).Triangle("excellent", 5, 10, 15))
        .Input("food", 0, 10, v => v
            .Trapezoid("rancid", -3, 0, 1, 3).Trapezoid("delicious", 7, 9, 10, 13));

    /// <summary>Lotfi Mamdani with the given operators and scheme (And = Minimum, Or = Maximum).</summary>
    public static FuzzySystem LotfiMamdani(TNorm implication, SNorm aggregation, Integration integration) =>
        Inputs(FuzzySystem.Mamdani())
            .Output("tip", 0, 30, v => v
                .Triangle("cheap", 0, 5, 10).Triangle("average", 10, 15, 20).Triangle("generous", 20, 25, 30))
            .Implication(implication)
            .Aggregation(aggregation)
            .Defuzzifier(Defuzzifier.Centroid(integration))
            .Rules(Rules)
            .Build();

    public static FuzzySystem LotfiSugeno() =>
        Inputs(FuzzySystem.Sugeno())
            .Output("tip", 0, 30, v => v.Constant("cheap", 5).Constant("average", 15).Constant("generous", 25))
            .And(TNorm.Minimum)
            .Or(SNorm.Maximum)
            .Rules(Rules)
            .Build();

    // ---- Accord.Fuzzy (single-precision). Its variables must span their labels, so the input variables use the label hull.

    public static Accord.Fuzzy.InferenceSystem Accord(int intervals)
    {
        var service = new Accord.Fuzzy.LinguisticVariable("service", -5, 15);
        service.AddLabel(new Accord.Fuzzy.FuzzySet("poor", new Accord.Fuzzy.TrapezoidalFunction(-5, 0, 5)));
        service.AddLabel(new Accord.Fuzzy.FuzzySet("good", new Accord.Fuzzy.TrapezoidalFunction(0, 5, 10)));
        service.AddLabel(new Accord.Fuzzy.FuzzySet("excellent", new Accord.Fuzzy.TrapezoidalFunction(5, 10, 15)));
        var food = new Accord.Fuzzy.LinguisticVariable("food", -3, 13);
        food.AddLabel(new Accord.Fuzzy.FuzzySet("rancid", new Accord.Fuzzy.TrapezoidalFunction(-3, 0, 1, 3)));
        food.AddLabel(new Accord.Fuzzy.FuzzySet("delicious", new Accord.Fuzzy.TrapezoidalFunction(7, 9, 10, 13)));
        var tip = new Accord.Fuzzy.LinguisticVariable("tip", 0, 30);
        tip.AddLabel(new Accord.Fuzzy.FuzzySet("cheap", new Accord.Fuzzy.TrapezoidalFunction(0, 5, 10)));
        tip.AddLabel(new Accord.Fuzzy.FuzzySet("average", new Accord.Fuzzy.TrapezoidalFunction(10, 15, 20)));
        tip.AddLabel(new Accord.Fuzzy.FuzzySet("generous", new Accord.Fuzzy.TrapezoidalFunction(20, 25, 30)));
        var db = new Accord.Fuzzy.Database();
        db.AddVariable(service);
        db.AddVariable(food);
        db.AddVariable(tip);
        var system = new Accord.Fuzzy.InferenceSystem(db, new Accord.Fuzzy.CentroidDefuzzifier(intervals),
            new Accord.Fuzzy.MinimumNorm(), new Accord.Fuzzy.MaximumCoNorm());
        system.NewRule("r1", "IF service IS poor OR food IS rancid THEN tip IS cheap");
        system.NewRule("r2", "IF service IS good THEN tip IS average");
        system.NewRule("r3", "IF service IS excellent OR food IS delicious THEN tip IS generous");
        return system;
    }

    public static float AccordEvaluate(Accord.Fuzzy.InferenceSystem system, double service, double food)
    {
        system.SetInput("service", (float)service);
        system.SetInput("food", (float)food);
        return system.Evaluate("tip");
    }

    // ---- FLS (Fuzzy Logic Sharp) ---------------------------------------------------------------------------

    /// <summary>
    /// FLS's own sampled centre-of-gravity routine (integer grid over the output range, max aggregation, the rule
    /// strength scaling the consequent). <c>CoGDefuzzification.Defuzzify</c> only calls it when a consequent is not a
    /// trapezoid/triangle; for triangles it takes a different closed-form shortcut (see ComparisonCheck).
    /// </summary>
    internal sealed class SampledCoG : IDefuzzification
    {
        private readonly CoGDefuzzification _inner = new();

        public double Defuzzify(System.Collections.Generic.List<IMembershipFunction> functions) => _inner._Defuzzify(functions);
    }

    public static IFuzzyEngine Fls(IDefuzzification defuzzification)
    {
        var service = new LinguisticVariable("service");
        var poor = service.MembershipFunctions.AddTriangle("poor", -5, 0, 5);
        var good = service.MembershipFunctions.AddTriangle("good", 0, 5, 10);
        var excellent = service.MembershipFunctions.AddTriangle("excellent", 5, 10, 15);
        var food = new LinguisticVariable("food");
        var rancid = food.MembershipFunctions.AddTrapezoid("rancid", -3, 0, 1, 3);
        var delicious = food.MembershipFunctions.AddTrapezoid("delicious", 7, 9, 10, 13);
        var tip = new LinguisticVariable("tip");
        var cheap = tip.MembershipFunctions.AddTriangle("cheap", 0, 5, 10);
        var average = tip.MembershipFunctions.AddTriangle("average", 10, 15, 20);
        var generous = tip.MembershipFunctions.AddTriangle("generous", 20, 25, 30);

        IFuzzyEngine engine = new FuzzyEngineFactory().Create(defuzzification);
        engine.Rules.Add(
            FLS.Rules.Rule.If(service.Is(poor).Or(food.Is(rancid))).Then(tip.Is(cheap)),
            FLS.Rules.Rule.If(service.Is(good)).Then(tip.Is(average)),
            FLS.Rules.Rule.If(service.Is(excellent).Or(food.Is(delicious))).Then(tip.Is(generous)));
        return engine;
    }

    public static double FlsEvaluate(IFuzzyEngine engine, double service, double food) =>
        engine.Defuzzify(new { service, food });

    // ---- Imagibee.Fuzzy (zero-order Sugeno) ----------------------------------------------------------------

    public sealed class ImagibeeTipper
    {
        // Input(x1, x2, x3, x4) is a trapezoid; a triangle (a, b, c) is Input(a, b, b, c).
        private readonly Fuzzy.Input _poor = new(-5, 0, 0, 5);
        private readonly Fuzzy.Input _good = new(0, 5, 5, 10);
        private readonly Fuzzy.Input _excellent = new(5, 10, 10, 15);
        private readonly Fuzzy.Input _rancid = new(-3, 0, 1, 3);
        private readonly Fuzzy.Input _delicious = new(7, 9, 10, 13);
        private readonly Fuzzy.Rule[] _rules;

        public ImagibeeTipper()
        {
            _rules =
            [
                new Fuzzy.Rule(() => Fuzzy.OR(_poor, _rancid), () => 5),
                new Fuzzy.Rule(() => _good, () => 15),
                new Fuzzy.Rule(() => Fuzzy.OR(_excellent, _delicious), () => 25),
            ];
        }

        public double Evaluate(double service, double food)
        {
            Fuzzy.Fuzzify(service, _poor, _good, _excellent);
            Fuzzy.Fuzzify(food, _rancid, _delicious);
            return Fuzzy.Defuzzify(_rules);
        }
    }

    public static double[] Points(int count, int seed)
    {
        var rng = new Random(seed);
        var data = new double[count * 2];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = rng.NextDouble() * 10;
        }
        return data;
    }
}
