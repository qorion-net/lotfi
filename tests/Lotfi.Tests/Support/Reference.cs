namespace Lotfi.Tests.Support;

/// <summary>
/// An independent, brute-force Mamdani reference: it evaluates rules straight from the public model and integrates
/// the aggregated membership function numerically, sharing no code with the library's pipelines.
/// </summary>
internal static class Reference
{
    public const int Samples = 1_000_000;

    public static double[] Activations(FuzzySystem system, IReadOnlyList<double> inputs)
    {
        var admitted = Admit(system, inputs);
        return system.Rules.Select(rule => Degree(system, rule.Antecedent, admitted) * rule.Weight).ToArray();
    }

    public static double[] Admit(FuzzySystem system, IReadOnlyList<double> inputs) =>
        system.Inputs.Select((v, i) => v.OutOfRange == OutOfRangePolicy.Clamp ? Math.Clamp(inputs[i], v.Min, v.Max) : inputs[i]).ToArray();

    public static double Degree(FuzzySystem system, Expression expression, double[] admitted)
    {
        switch (expression)
        {
            case Proposition p:
                var input = system.Inputs[p.VariableName];
                var degree = input.Terms[p.TermName].Membership(admitted[input.Index]);
                for (var i = p.Hedges.Count - 1; i >= 0; i--)
                {
                    degree = p.Hedges[i].Apply(degree);
                }

                return degree;
            case AndExpression and:
                return system.Conjunction.Compute(Degree(system, and.Left, admitted), Degree(system, and.Right, admitted));
            case OrExpression or:
                return system.Disjunction.Compute(Degree(system, or.Left, admitted), Degree(system, or.Right, admitted));
            default:
                throw new InvalidOperationException();
        }
    }

    /// <summary>The aggregated output membership at x: S over consequents of T(activation, μ_term(x)).</summary>
    public static Func<double, double> AggregatedSet(FuzzySystem system, string outputName, double[] activations)
    {
        var output = system.Outputs[outputName];
        var parts = new List<(double Activation, Term Term)>();
        for (var r = 0; r < system.Rules.Count; r++)
        {
            foreach (var c in system.Rules[r].Consequents.Where(c => c.VariableName == outputName))
            {
                if (activations[r] > 0)
                {
                    parts.Add((activations[r], output.Terms[c.TermName]));
                }
            }
        }

        return x =>
        {
            var acc = 0.0;
            foreach (var (activation, term) in parts)
            {
                acc = output.Aggregation.Compute(acc, system.Implication.Compute(activation, term.Membership(x)));
            }

            return acc;
        };
    }

    public static double Area(Func<double, double> f, double min, double max, int n = Samples)
    {
        var h = (max - min) / n;
        var sum = 0.0;
        for (var i = 0; i < n; i++)
        {
            sum += f(min + ((i + 0.5) * h));
        }

        return sum * h;
    }

    public static double Centroid(Func<double, double> f, double min, double max, int n = Samples)
    {
        var h = (max - min) / n;
        double moment = 0, mass = 0;
        for (var i = 0; i < n; i++)
        {
            var x = min + ((i + 0.5) * h);
            var y = f(x);
            moment += x * y;
            mass += y;
        }

        return moment / mass;
    }

    public static double Bisector(Func<double, double> f, double min, double max, int n = Samples)
    {
        var h = (max - min) / n;
        var values = new double[n];
        var total = 0.0;
        for (var i = 0; i < n; i++)
        {
            values[i] = f(min + ((i + 0.5) * h));
            total += values[i];
        }

        var cumulative = 0.0;
        for (var i = 0; i < n; i++)
        {
            if (cumulative + values[i] >= total / 2)
            {
                // Interpolate inside the sample cell for sub-cell accuracy.
                var fraction = values[i] > 0 ? ((total / 2) - cumulative) / values[i] : 0.5;
                return min + ((i + fraction) * h);
            }

            cumulative += values[i];
        }

        return max;
    }

    public static double Max(Func<double, double> f, double min, double max, int n = Samples)
    {
        var h = (max - min) / n;
        var best = double.NegativeInfinity;
        for (var i = 0; i <= n; i++)
        {
            best = Math.Max(best, f(min + (i * h)));
        }

        return best;
    }
}
