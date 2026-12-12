namespace Lotfi.DocGen;

/// <summary>The tipping system of the quick start (SPEC section 2.1), shared by all tipper figures.</summary>
internal static class TipperModel
{
    public const double Service = 3.0;
    public const double Food = 8.0;

    public static FuzzySystem Build() => FuzzySystem.Mamdani()
        .Named("tipper")
        .Input("service", 0, 10, v => v
            .Gaussian("poor", center: 0, sigma: 1.5)
            .Gaussian("good", center: 5, sigma: 1.5)
            .Gaussian("excellent", center: 10, sigma: 1.5))
        .Input("food", 0, 10, v => v
            .Trapezoid("rancid", 0, 0, 1, 3)
            .Trapezoid("delicious", 7, 9, 10, 10))
        .Output("tip", 0, 30, v => v
            .Triangle("cheap", 0, 5, 10)
            .Triangle("average", 10, 15, 20)
            .Triangle("generous", 20, 25, 30))
        .Rules("""
            if service is poor or food is rancid then tip is cheap
            if service is good then tip is average
            if service is excellent or food is delicious then tip is generous
            """)
        .Build();

    /// <summary>The trace of the worked example: service 3, food 8.</summary>
    public static Explanation Explain(FuzzySystem system) => system.Explain(("service", Service), ("food", Food));

    /// <summary>The same system with another centroid integration.</summary>
    public static FuzzySystem WithIntegration(FuzzySystem system, Integration integration) =>
        system.ToBuilder().Defuzzifier(Defuzzifier.Centroid(integration)).Build();

    /// <summary>
    /// The series colour (0, 1, 2) of every term, so that colour follows the rule across figures: an output term takes
    /// its position among the tip terms, and an input term the colour of the consequent of the one rule it appears in.
    /// </summary>
    public static Dictionary<(string Variable, string Term), int> Colours(FuzzySystem system)
    {
        var tip = system.Outputs["tip"];
        var colours = tip.Terms.Select((t, i) => (t.Name, i)).ToDictionary(p => ("tip", p.Name), p => p.i);
        foreach (var rule in system.Rules)
        {
            var colour = colours[("tip", rule.Consequents.Single().TermName)];
            foreach (var proposition in Propositions(rule.Antecedent))
            {
                var key = (proposition.VariableName, proposition.TermName);
                if (colours.TryGetValue(key, out var existing) && existing != colour)
                {
                    throw new InvalidOperationException($"{key} appears in rules with different consequents; colour by rule is ambiguous.");
                }

                colours[key] = colour;
            }
        }

        foreach (var input in system.Inputs)
        {
            foreach (var term in input.Terms)
            {
                if (!colours.ContainsKey((input.Name, term.Name)))
                {
                    throw new InvalidOperationException($"{input.Name} is {term.Name} appears in no rule; it has no colour.");
                }
            }
        }

        return colours;

        static IEnumerable<Proposition> Propositions(Expression expression) => expression switch
        {
            Proposition p => [p],
            AndExpression a => Propositions(a.Left).Concat(Propositions(a.Right)),
            OrExpression o => Propositions(o.Left).Concat(Propositions(o.Right)),
            _ => throw new InvalidOperationException($"Unexpected antecedent {expression}."),
        };
    }

    /// <summary>
    /// Checks that the default centroid of the tipper is the analytic one (it equals <see cref="Integration.Exact"/>
    /// bit for bit) and returns that scheme, whose <see cref="Integration.Resolution"/> is its number of samples: 0.
    /// </summary>
    public static Integration VerifiedExact(FuzzySystem system)
    {
        var byDefault = system.Evaluate(("service", Service), ("food", Food)).Value;
        var analytic = WithIntegration(system, Integration.Exact).Evaluate(("service", Service), ("food", Food)).Value;
        if (!byDefault.Equals(analytic))
        {
            throw new InvalidOperationException($"The default centroid ({byDefault}) is not the exact one ({analytic}); the figures claim it is.");
        }

        return Integration.Exact;
    }
}
