using System;
using BenchmarkDotNet.Attributes;

namespace Lotfi.Benchmarks;

/// <summary>
/// Cost of one evaluation on the allocation-free span path with an explicit workspace, for representative systems.
/// One operation = one evaluation; each invocation cycles through 64 pre-generated random inputs.
/// </summary>
[MemoryDiagnoser]
public class EvaluationBenchmarks
{
    private const int Points = 64;

    private sealed class Case
    {
        public required FuzzySystem System;
        public required double[] Inputs;
        public required double[] Outputs;
        public required FuzzyWorkspace Workspace;

        public static Case Of(FuzzySystem s) => new()
        {
            System = s,
            Inputs = Models.RandomInputs(s, Points),
            Outputs = new double[s.Outputs.Count],
            Workspace = s.CreateWorkspace(),
        };

        public double Run()
        {
            int n = System.Inputs.Count;
            double acc = 0;
            for (int i = 0; i < Points; i++)
            {
                System.Evaluate(Inputs.AsSpan(i * n, n), Outputs, Workspace);
                acc += Outputs[0];
            }
            return acc;
        }
    }

    private Case _tipper = null!, _gameAi = null!, _controller = null!, _sugeno = null!, _sugenoLinear = null!, _tsukamoto = null!;

    [GlobalSetup]
    public void Setup()
    {
        _tipper = Case.Of(Models.Tipper(Integration.Exact));
        _gameAi = Case.Of(Models.GameAi(Integration.Exact));
        _controller = Case.Of(Models.Controller49(Integration.Exact));
        _sugeno = Case.Of(Models.SugenoConstants());
        _sugenoLinear = Case.Of(Models.SugenoLinear());
        _tsukamoto = Case.Of(Models.Tsukamoto());
    }

    [Benchmark(Description = "Mamdani tipper (2 in, 3 rules, exact)", OperationsPerInvoke = Points)]
    public double Tipper() => _tipper.Run();

    [Benchmark(Description = "Mamdani game AI (3 in x 3 terms, 2 out, 15 rules, exact)", OperationsPerInvoke = Points)]
    public double GameAi() => _gameAi.Run();

    [Benchmark(Description = "Mamdani controller (2 in x 7 terms, 49 rules, exact)", OperationsPerInvoke = Points)]
    public double Controller49() => _controller.Run();

    [Benchmark(Description = "Sugeno tipper, constant consequents", OperationsPerInvoke = Points)]
    public double SugenoConstants() => _sugeno.Run();

    [Benchmark(Description = "Sugeno tipper, linear consequents", OperationsPerInvoke = Points)]
    public double SugenoLinear() => _sugenoLinear.Run();

    [Benchmark(Description = "Tsukamoto tipper (Z-shape / sigmoid / S-shape)", OperationsPerInvoke = Points)]
    public double Tsukamoto() => _tsukamoto.Run();
}
