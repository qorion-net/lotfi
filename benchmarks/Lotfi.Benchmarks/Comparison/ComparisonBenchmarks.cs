using System;
using BenchmarkDotNet.Attributes;

namespace Lotfi.Benchmarks.Comparison;

/// <summary>
/// Opt-in (<c>-p:LotfiComparison=true</c>). Every row is verified numerically by the <c>compare-check</c> console
/// mode before it is timed. One operation = one evaluation; each invocation cycles through 64 random (service, food)
/// pairs. Lotfi is called through the span overload with an explicit workspace, the libraries through their only API.
/// </summary>
[MemoryDiagnoser]
public class ComparisonAccordBenchmarks
{
    private const int Points = 64;

    [Params(100, 1000)]
    public int Intervals { get; set; }

    private double[] _x = null!;
    private Accord.Fuzzy.InferenceSystem _accord = null!;
    private FuzzySystem _lotfiSampled = null!, _lotfiExact = null!;
    private FuzzyWorkspace _wsSampled = null!, _wsExact = null!;
    private readonly double[] _out = new double[1];

    [GlobalSetup]
    public void Setup()
    {
        _x = ComparisonModels.Points(Points, 1);
        _accord = ComparisonModels.Accord(Intervals);
        _lotfiSampled = ComparisonModels.LotfiMamdani(TNorm.Minimum, SNorm.UnboundedSum, Integration.Riemann(Intervals + 1));
        _lotfiExact = ComparisonModels.LotfiMamdani(TNorm.Minimum, SNorm.UnboundedSum, Integration.Exact);
        _wsSampled = _lotfiSampled.CreateWorkspace();
        _wsExact = _lotfiExact.CreateWorkspace();
    }

    [Benchmark(Description = "Accord.Fuzzy (SetInput x2 + Evaluate)", OperationsPerInvoke = Points)]
    public double Accord()
    {
        double acc = 0;
        for (int i = 0; i < Points; i++)
        {
            acc += ComparisonModels.AccordEvaluate(_accord, _x[2 * i], _x[(2 * i) + 1]);
        }
        return acc;
    }

    [Benchmark(Baseline = true, Description = "Lotfi Riemann(N+1), same scheme", OperationsPerInvoke = Points)]
    public double LotfiSampled() => Run(_lotfiSampled, _wsSampled);

    [Benchmark(Description = "Lotfi Exact, same model", OperationsPerInvoke = Points)]
    public double LotfiExact() => Run(_lotfiExact, _wsExact);

    private double Run(FuzzySystem system, FuzzyWorkspace ws)
    {
        double acc = 0;
        for (int i = 0; i < Points; i++)
        {
            system.Evaluate(_x.AsSpan(2 * i, 2), _out, ws);
            acc += _out[0];
        }
        return acc;
    }
}

[MemoryDiagnoser]
public class ComparisonSugenoBenchmarks
{
    private const int Points = 64;

    private double[] _x = null!;
    private ComparisonModels.ImagibeeTipper _imagibee = null!;
    private FuzzySystem _lotfi = null!;
    private FuzzyWorkspace _ws = null!;
    private readonly double[] _out = new double[1];

    [GlobalSetup]
    public void Setup()
    {
        _x = ComparisonModels.Points(Points, 3);
        _imagibee = new ComparisonModels.ImagibeeTipper();
        _lotfi = ComparisonModels.LotfiSugeno();
        _ws = _lotfi.CreateWorkspace();
    }

    [Benchmark(Description = "Imagibee.Fuzzy (zero-order Sugeno)", OperationsPerInvoke = Points)]
    public double Imagibee()
    {
        double acc = 0;
        for (int i = 0; i < Points; i++)
        {
            acc += _imagibee.Evaluate(_x[2 * i], _x[(2 * i) + 1]);
        }
        return acc;
    }

    [Benchmark(Baseline = true, Description = "Lotfi Sugeno (min / max, weighted average)", OperationsPerInvoke = Points)]
    public double Lotfi()
    {
        double acc = 0;
        for (int i = 0; i < Points; i++)
        {
            _lotfi.Evaluate(_x.AsSpan(2 * i, 2), _out, _ws);
            acc += _out[0];
        }
        return acc;
    }
}
