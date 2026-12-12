using System;
using BenchmarkDotNet.Attributes;

namespace Lotfi.Benchmarks;

/// <summary>
/// The same system and inputs under each integration scheme (span path, explicit workspace).
/// The accuracy counterpart is the console mode: <c>dotnet run -c Release -- accuracy</c>.
/// </summary>
[MemoryDiagnoser]
public class DefuzzificationBenchmarks
{
    private const int Points = 64;

    [Params("Tipper", "GameAi", "Controller49")]
    public string Model { get; set; } = "";

    [Params("Exact", "Midpoint(100)", "Midpoint(1000)", "Riemann(101)", "Trapezoid(1001)")]
    public string Scheme { get; set; } = "";

    private FuzzySystem _system = null!;
    private double[] _inputs = null!;
    private double[] _outputs = null!;
    private FuzzyWorkspace _workspace = null!;

    [GlobalSetup]
    public void Setup()
    {
        Integration integration = Scheme switch
        {
            "Exact" => Integration.Exact,
            "Midpoint(100)" => Integration.Midpoint(100),
            "Midpoint(1000)" => Integration.Midpoint(1000),
            "Riemann(101)" => Integration.Riemann(101),
            "Trapezoid(1001)" => Integration.Trapezoid(1001),
            _ => throw new InvalidOperationException(Scheme),
        };
        _system = Model switch
        {
            "Tipper" => Models.Tipper(integration),
            "GameAi" => Models.GameAi(integration),
            "Controller49" => Models.Controller49(integration),
            _ => throw new InvalidOperationException(Model),
        };
        _inputs = Models.RandomInputs(_system, Points);
        _outputs = new double[_system.Outputs.Count];
        _workspace = _system.CreateWorkspace();
    }

    [Benchmark(OperationsPerInvoke = Points)]
    public double Evaluate()
    {
        int n = _system.Inputs.Count;
        double acc = 0;
        for (int i = 0; i < Points; i++)
        {
            _system.Evaluate(_inputs.AsSpan(i * n, n), _outputs, _workspace);
            acc += _outputs[0];
        }
        return acc;
    }
}
