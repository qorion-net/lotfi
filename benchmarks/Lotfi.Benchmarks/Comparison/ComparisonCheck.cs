using System;
using FLS;

namespace Lotfi.Benchmarks.Comparison;

/// <summary>
/// Console mode <c>compare-check</c>: verifies that each third-party library reproduces Lotfi's matching scheme on a
/// 21 x 21 grid over [0,10]^2 before any timing is trusted. Prints the measured differences.
/// </summary>
internal static class ComparisonCheck
{
    private const int Grid = 21;

    public static bool Run()
    {
        bool ok = true;
        Console.WriteLine("Numerical agreement on a 21 x 21 grid over service, food in [0, 10] (441 points).");
        Console.WriteLine();

        // Accord.Fuzzy: constraints are summed (unbounded-sum aggregation), min implication, left Riemann sum over
        // `intervals` equal steps, single-precision arithmetic. (The output sets only touch where they are zero, so on
        // this model sum and max aggregation coincide.)
        foreach (int n in new[] { 100, 1000 })
        {
            var accord = ComparisonModels.Accord(n);
            var matched = ComparisonModels.LotfiMamdani(TNorm.Minimum, SNorm.UnboundedSum, Integration.Riemann(n + 1));
            var exact = ComparisonModels.LotfiMamdani(TNorm.Minimum, SNorm.UnboundedSum, Integration.Exact);
            double dMatched = MaxDiff((s, f) => ComparisonModels.AccordEvaluate(accord, s, f), Lotfi(matched));
            double dExact = MaxDiff((s, f) => ComparisonModels.AccordEvaluate(accord, s, f), Lotfi(exact));
            const double tolerance = 1e-3;   // single precision
            ok &= Print($"Accord.Fuzzy CentroidDefuzzifier({n}) vs Lotfi Riemann({n + 1}) [min implication, unbounded-sum aggregation]",
                dMatched, tolerance);
            Console.WriteLine($"      for context: Accord vs Lotfi Exact (same model) {dExact:E2}");
        }

        // FLS: its sampled CoG routine (integer grid 0..30 = 31 points incl. both ends), product scaling of the
        // consequent, max aggregation, double precision. A NEW engine is used for every point: FLS 1.1.6 never
        // resets a consequent's PremiseModifier (the setter only accepts larger values), so a reused engine returns
        // history-dependent results. That is reported below and is why FLS is not part of the timing benchmarks.
        {
            var matched = Lotfi(ComparisonModels.LotfiMamdani(TNorm.AlgebraicProduct, SNorm.Maximum, Integration.Riemann(31)));
            var exact = Lotfi(ComparisonModels.LotfiMamdani(TNorm.AlgebraicProduct, SNorm.Maximum, Integration.Exact));
            double dFresh = MaxDiff((s, f) => ComparisonModels.FlsEvaluate(ComparisonModels.Fls(new ComparisonModels.SampledCoG()), s, f), matched);
            ok &= Print("FLS sampled CoG, fresh engine per evaluation, vs Lotfi Riemann(31) [product implication, max aggregation]",
                dFresh, 1e-9);

            var reused = ComparisonModels.Fls(new ComparisonModels.SampledCoG());
            double dReused = 0;
            int wrong = 0;
            for (int i = 0; i < Grid; i++)
            {
                for (int j = 0; j < Grid; j++)
                {
                    double s = i * 10.0 / (Grid - 1), f = j * 10.0 / (Grid - 1);
                    double d = Math.Abs(ComparisonModels.FlsEvaluate(reused, s, f) - matched(s, f));
                    dReused = Math.Max(dReused, d);
                    if (d > 1e-9)
                    {
                        wrong++;
                    }
                }
            }
            Console.WriteLine($"  INFO FLS engine REUSED across the same 441 points (row-major order): {wrong} points differ from Lotfi by more than 1e-9, max |diff| = {dReused:E2}");

            double dDefault = MaxDiff((s, f) => ComparisonModels.FlsEvaluate(ComparisonModels.Fls(new CoGDefuzzification()), s, f), exact);
            Console.WriteLine($"  INFO FLS default CoG (closed-form shortcut for trapezoid/triangle consequents), fresh engine, vs Lotfi Exact [product / max]: max |diff| = {dDefault:E2} (equal here only because the consequent sets do not overlap)");
        }

        // Imagibee.Fuzzy: zero-order Sugeno with min/max, weighted average, double precision.
        {
            var imagibee = new ComparisonModels.ImagibeeTipper();
            var sugeno = ComparisonModels.LotfiSugeno();
            double d = MaxDiff(imagibee.Evaluate, Lotfi(sugeno));
            ok &= Print("Imagibee.Fuzzy Defuzzify vs Lotfi Sugeno [min / max, weighted average]", d, 1e-12);
        }

        Console.WriteLine();
        Console.WriteLine(ok ? "All benchmarked comparisons agree within their tolerance." : "AT LEAST ONE COMPARISON FAILED.");
        return ok;
    }

    private static Func<double, double, double> Lotfi(FuzzySystem system)
    {
        var workspace = system.CreateWorkspace();
        var inputs = new double[2];
        var outputs = new double[1];
        return (s, f) =>
        {
            inputs[0] = s;
            inputs[1] = f;
            system.Evaluate(inputs, outputs, workspace);
            return outputs[0];
        };
    }

    private static double MaxDiff(Func<double, double, double> a, Func<double, double, double> b)
    {
        double max = 0;
        for (int i = 0; i < Grid; i++)
        {
            for (int j = 0; j < Grid; j++)
            {
                double s = i * 10.0 / (Grid - 1), f = j * 10.0 / (Grid - 1);
                max = Math.Max(max, Math.Abs(a(s, f) - b(s, f)));
            }
        }
        return max;
    }

    private static bool Print(string what, double diff, double tolerance)
    {
        bool pass = diff <= tolerance;
        Console.WriteLine($"  {(pass ? "OK  " : "FAIL")} {what}: max |diff| = {diff:E2} (tolerance {tolerance:E0})");
        return pass;
    }
}
