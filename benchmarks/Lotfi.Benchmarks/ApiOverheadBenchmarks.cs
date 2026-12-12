using System;
using BenchmarkDotNet.Attributes;

namespace Lotfi.Benchmarks;

/// <summary>
/// The convenience API against the span overloads, on the SPEC tipper (exact). One operation = one evaluation of
/// one (service, food) pair; each invocation cycles through 64 pre-generated pairs.
/// </summary>
[MemoryDiagnoser]
public class ApiOverheadBenchmarks
{
    private const int Points = 64;

    private FuzzySystem _system = null!;
    private double[] _inputs = null!;
    private double[] _outputs = null!;
    private FuzzyWorkspace _workspace = null!;

    [GlobalSetup]
    public void Setup()
    {
        _system = Models.Tipper(Integration.Exact);
        _inputs = Models.RandomInputs(_system, Points);
        _outputs = new double[1];
        _workspace = _system.CreateWorkspace();
    }

    [Benchmark(Description = "Evaluate((\"service\", x), (\"food\", y))[\"tip\"]", OperationsPerInvoke = Points)]
    public double NamedTuples()
    {
        double acc = 0;
        for (int i = 0; i < Points; i++)
        {
            acc += _system.Evaluate(("service", _inputs[2 * i]), ("food", _inputs[(2 * i) + 1]))["tip"];
        }
        return acc;
    }

    [Benchmark(Description = "Evaluate(ReadOnlySpan<double>) -> FuzzyResult", OperationsPerInvoke = Points)]
    public double SpanToResult()
    {
        double acc = 0;
        for (int i = 0; i < Points; i++)
        {
            acc += _system.Evaluate(_inputs.AsSpan(2 * i, 2))[0];
        }
        return acc;
    }

    [Benchmark(Description = "Evaluate(span, span), pooled workspace", OperationsPerInvoke = Points)]
    public double SpanPooled()
    {
        double acc = 0;
        for (int i = 0; i < Points; i++)
        {
            _system.Evaluate(_inputs.AsSpan(2 * i, 2), _outputs);
            acc += _outputs[0];
        }
        return acc;
    }

    [Benchmark(Description = "Evaluate(span, span, workspace), explicit workspace", OperationsPerInvoke = Points)]
    public double SpanWorkspace()
    {
        double acc = 0;
        for (int i = 0; i < Points; i++)
        {
            _system.Evaluate(_inputs.AsSpan(2 * i, 2), _outputs, _workspace);
            acc += _outputs[0];
        }
        return acc;
    }
}
