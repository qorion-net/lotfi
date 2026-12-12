using System;
using System.Collections.Generic;
using System.Linq;

namespace Lotfi.Conformance;

/// <summary>
/// An independent brute-force Mamdani evaluator used to validate Lotfi's exact pipeline. It reads the public model
/// (variables, terms, rules, operators), evaluates the antecedents itself, implements the exactly integrable
/// implications (Minimum, AlgebraicProduct, BoundedDifference) and aggregations (Maximum, BoundedSum, UnboundedSum)
/// from their definitions, integrates the aggregated set with <see cref="Samples"/> midpoint samples using
/// compensated sums (centroid, bisector), and locates the maxima on those samples refined by bisection on the
/// aggregated membership function. It shares no code with Lotfi's pipelines or sampling schemes; only the membership
/// functions, hedges and antecedent norms of the model are called (those are verified separately by the probe suites).
/// </summary>
internal sealed class BruteForce
{
    /// <summary>The number of midpoint samples over each output range.</summary>
    public const int Samples = 2_000_000;

    /// <summary>The implications implemented here: <c>min(α, μ)</c>, <c>α·μ</c>, <c>max(0, α + μ − 1)</c>.</summary>
    private static readonly string[] Implications = ["Minimum", "AlgebraicProduct", "BoundedDifference"];

    /// <summary>The aggregations implemented here: <c>max(s, t)</c>, <c>min(1, s + t)</c>, <c>s + t</c>.</summary>
    private static readonly string[] Aggregations = ["Maximum", "BoundedSum", "UnboundedSum"];

    private readonly FuzzySystem _system;
    private readonly Dictionary<(int Output, int Term), double[]> _tables = [];

    /// <summary>Creates an evaluator for a system. Thread-safe: concurrent evaluations need their own buffers.</summary>
    /// <param name="system">The system (any integration; only its definition is read).</param>
    public BruteForce(FuzzySystem system) => _system = system;

    /// <summary>The sample spacing of an output.</summary>
    /// <param name="output">The output index.</param>
    /// <returns><c>(max − min) / Samples</c>.</returns>
    public double Spacing(int output) => (_system.Outputs[output].Max - _system.Outputs[output].Min) / Samples;

    /// <summary>
    /// The crisp value of an output, or NaN when no rule fired or the set has no area (the caller compares those with the
    /// output default separately).
    /// </summary>
    /// <param name="inputs">The inputs in declared order.</param>
    /// <param name="output">The output index.</param>
    /// <param name="buffer">Scratch space for <see cref="Samples"/> values, owned by the calling thread.</param>
    /// <returns>The value before <c>ClampToRange</c>.</returns>
    public double Evaluate(double[] inputs, int output, double[] buffer)
    {
        var variable = _system.Outputs[output];
        var admitted = inputs.Select((x, i) => _system.Inputs[i].OutOfRange == OutOfRangePolicy.Clamp ? Math.Min(Math.Max(x, _system.Inputs[i].Min), _system.Inputs[i].Max) : x).ToArray();
        var fired = new List<(double Activation, int Term)>();
        foreach (var rule in _system.Rules)
        {
            var activation = Degree(rule.Antecedent, admitted) * rule.Weight;
            if (!(activation > 0))
            {
                continue;
            }

            foreach (var consequent in rule.Consequents.Where(c => c.VariableName == variable.Name))
            {
                fired.Add((activation, variable.Terms.IndexOf(consequent.TermName)));
            }
        }

        if (fired.Count == 0)
        {
            return double.NaN;
        }

        var aggregated = buffer;
        Array.Clear(aggregated);
        var implication = Array.IndexOf(Implications, _system.Implication.Name);
        var aggregation = Array.IndexOf(Aggregations, variable.Aggregation.Name);
        if (implication < 0 || aggregation < 0)
        {
            throw new NotSupportedException($"The brute-force reference implements the implications {string.Join(", ", Implications)} and the aggregations {string.Join(", ", Aggregations)}.");
        }

        foreach (var (activation, term) in fired)
        {
            var mu = Table(output, term);
            for (var i = 0; i < Samples; i++)
            {
                aggregated[i] = Aggregate(aggregation, aggregated[i], Imply(implication, activation, mu[i]));
            }
        }

        // The aggregated membership at any x, for locating the maxima exactly.
        double Membership(double x)
        {
            var value = 0.0;
            foreach (var (activation, term) in fired)
            {
                value = Aggregate(aggregation, value, Imply(implication, activation, variable.Terms[term].Function.Evaluate(x)));
            }

            return value;
        }

        return variable.Defuzzifier.Kind is DefuzzifierKind.Centroid or DefuzzifierKind.Bisector
            ? Integrate(variable.Defuzzifier.Kind, variable.Min, variable.Max, aggregated)
            : Maxima(variable.Defuzzifier.Kind, variable.Min, variable.Max, aggregated, Membership);
    }

    private static double Imply(int implication, double activation, double mu) =>
        implication == 0 ? Math.Min(activation, mu) : implication == 1 ? activation * mu : Math.Max(0.0, activation + mu - 1.0);

    private static double Aggregate(int aggregation, double accumulated, double implied) =>
        aggregation == 0 ? Math.Max(accumulated, implied) : aggregation == 1 ? Math.Min(1.0, accumulated + implied) : accumulated + implied;

    /// <summary>
    /// The maxima (SPEC 2.4): the cells near the top locate every region where the set comes within 10⁻³ of its
    /// sampled peak; inside each region the local peak is found by ternary search and the extent of the set at
    /// <c>peak·(1 − 10⁻¹²)</c> by bisection on the membership function, so plateau ends, jumps and isolated peaks are
    /// located to rounding precision. Mean of maxima is length-weighted over plateaus, else the mean of isolated points.
    /// </summary>
    private static double Maxima(DefuzzifierKind kind, double min, double max, double[] mu, Func<double, double> membership)
    {
        var h = (max - min) / mu.Length;
        var sampled = mu.Max();
        if (!(sampled > 0))
        {
            return double.NaN;
        }

        var candidates = new List<(double Lo, double Hi, double Arg, double Peak)>();
        for (var i = 0; i < mu.Length; i++)
        {
            if (mu[i] < sampled * (1 - 1e-3))
            {
                continue;
            }

            var j = i;
            while (j + 1 < mu.Length && mu[j + 1] >= sampled * (1 - 1e-3))
            {
                j++;
            }

            double lo = Math.Max(min, min + ((i - 1) * h)), hi = Math.Min(max, min + ((j + 2) * h));
            double a = lo, b = hi;
            for (var k = 0; k < 200; k++)
            {
                double m1 = a + ((b - a) / 3), m2 = b - ((b - a) / 3);
                if (membership(m1) < membership(m2))
                {
                    a = m1;
                }
                else
                {
                    b = m2;
                }
            }

            var cell = i;
            for (var k = i + 1; k <= j; k++)
            {
                cell = mu[k] > mu[cell] ? k : cell;
            }

            var best = membership(0.5 * (a + b)) >= mu[cell] ? 0.5 * (a + b) : min + ((cell + 0.5) * h);
            candidates.Add((lo, hi, best, membership(best)));
            i = j;
        }

        var level = candidates.Max(c => c.Peak) * (1 - 1e-12);
        var regions = new List<(double Start, double End)>();
        foreach (var (lo, hi, arg, peak) in candidates.Where(c => c.Peak >= level))
        {
            regions.Add((Edge(membership, level, lo, arg), Edge(membership, level, hi, arg)));
        }

        if (kind == DefuzzifierKind.SmallestOfMaxima)
        {
            return regions.Min(r => r.Start);
        }

        if (kind == DefuzzifierKind.LargestOfMaxima)
        {
            return regions.Max(r => r.End);
        }

        var plateaus = regions.Where(r => r.End - r.Start > 1e-9 * (max - min)).ToList();
        return plateaus.Count > 0
            ? plateaus.Sum(r => 0.5 * (r.Start + r.End) * (r.End - r.Start)) / plateaus.Sum(r => r.End - r.Start)
            : regions.Average(r => 0.5 * (r.Start + r.End));
    }

    /// <summary>The point between <paramref name="outside"/> and <paramref name="inside"/> where the set crosses <paramref name="level"/>.</summary>
    private static double Edge(Func<double, double> membership, double level, double outside, double inside)
    {
        if (membership(outside) >= level)
        {
            return outside;
        }

        for (var k = 0; k < 200 && outside != inside; k++)
        {
            var middle = 0.5 * (outside + inside);
            if (middle == outside || middle == inside)
            {
                break;
            }

            if (membership(middle) >= level)
            {
                inside = middle;
            }
            else
            {
                outside = middle;
            }
        }

        return inside;
    }

    private static double Integrate(DefuzzifierKind kind, double min, double max, double[] mu)
    {
        var h = (max - min) / mu.Length;
        var origin = 0.5 * (min + max);
        switch (kind)
        {
            case DefuzzifierKind.Centroid:
            {
                var mass = new Neumaier();
                var moment = new Neumaier();
                for (var i = 0; i < mu.Length; i++)
                {
                    mass.Add(mu[i]);
                    moment.Add((min + ((i + 0.5) * h) - origin) * mu[i]);
                }

                return mass.Sum > 0 ? origin + (moment.Sum / mass.Sum) : double.NaN;
            }

            case DefuzzifierKind.Bisector:
            {
                var total = new Neumaier();
                foreach (var m in mu)
                {
                    total.Add(m);
                }

                if (!(total.Sum > 0))
                {
                    return double.NaN;
                }

                // The left-most and right-most points that halve the mass (each cell's mass spread uniformly); their
                // midpoint is the bisector, and the centre of a zero-membership gap when the half mass ends on one.
                var half = total.Sum / 2;
                var threshold = half - (1e-9 * total.Sum);
                return 0.5 * (Sweep(mu, min, h, half, threshold, fromLeft: true) + Sweep(mu, min, h, half, threshold, fromLeft: false));
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only centroid and bisector are integrals.");
        }
    }

    private static double Sweep(double[] mu, double min, double h, double half, double threshold, bool fromLeft)
    {
        var cumulative = new Neumaier();
        for (var k = 0; k < mu.Length; k++)
        {
            var i = fromLeft ? k : mu.Length - 1 - k;
            var before = cumulative.Sum;
            cumulative.Add(mu[i]);
            if (mu[i] > 0 && cumulative.Sum >= threshold)
            {
                var fraction = Math.Min(1.0, Math.Max(0.0, (half - before) / mu[i]));
                return fromLeft ? min + ((i + fraction) * h) : min + ((i + 1 - fraction) * h);
            }
        }

        return fromLeft ? min + (mu.Length * h) : min;
    }

    private double[] Table(int output, int term)
    {
        lock (_tables)
        {
            if (!_tables.TryGetValue((output, term), out var table))
            {
                var variable = _system.Outputs[output];
                var function = variable.Terms[term].Function;
                var h = (variable.Max - variable.Min) / Samples;
                table = new double[Samples];
                for (var i = 0; i < Samples; i++)
                {
                    table[i] = function.Evaluate(variable.Min + ((i + 0.5) * h));
                }

                _tables.Add((output, term), table);
            }

            return table;
        }
    }

    private double Degree(Expression expression, double[] admitted)
    {
        switch (expression)
        {
            case Proposition proposition:
                var input = _system.Inputs[proposition.VariableName];
                var degree = input.Terms[proposition.TermName].Membership(admitted[input.Index]);
                for (var i = proposition.Hedges.Count - 1; i >= 0; i--)
                {
                    degree = proposition.Hedges[i].Apply(degree);
                }

                return degree;
            case AndExpression and:
                return _system.Conjunction.Compute(Degree(and.Left, admitted), Degree(and.Right, admitted));
            case OrExpression or:
                return _system.Disjunction.Compute(Degree(or.Left, admitted), Degree(or.Right, admitted));
            default:
                throw new NotSupportedException($"Unknown expression {expression.GetType().Name}.");
        }
    }

    /// <summary>Neumaier's compensated summation.</summary>
    private sealed class Neumaier
    {
        private double _sum;
        private double _compensation;

        public double Sum => _sum + _compensation;

        public void Add(double value)
        {
            var t = _sum + value;
            _compensation += Math.Abs(_sum) >= Math.Abs(value) ? (_sum - t) + value : (value - t) + _sum;
            _sum = t;
        }
    }
}
