using System;
using System.Globalization;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;

namespace Lotfi.Benchmarks;

/// <summary>Adds a millions-of-evaluations-per-second column (the operation unit here is one evaluation).</summary>
public sealed class ThroughputConfig : ManualConfig
{
    public ThroughputConfig() => AddColumn(new MillionEvalsPerSecondColumn());

    private sealed class MillionEvalsPerSecondColumn : IColumn
    {
        public string Id => nameof(MillionEvalsPerSecondColumn);
        public string ColumnName => "Mevals/s";
        public bool AlwaysShow => true;
        public ColumnCategory Category => ColumnCategory.Custom;
        public int PriorityInCategory => 0;
        public bool IsNumeric => true;
        public UnitType UnitType => UnitType.Dimensionless;
        public string Legend => "Aggregate evaluations per second across all threads, in millions (1000 / mean ns per evaluation)";
        public bool IsAvailable(Summary summary) => true;
        public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => false;

        public string GetValue(Summary summary, BenchmarkCase benchmarkCase)
        {
            var stats = summary[benchmarkCase]?.ResultStatistics;
            return stats is null ? "NA" : (1000.0 / stats.Mean).ToString("F2", CultureInfo.InvariantCulture);
        }

        public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style) => GetValue(summary, benchmarkCase);
    }
}

/// <summary>
/// <c>Parallel.For</c> over one shared system. One operation = one evaluation, so the mean is wall-clock time per
/// evaluation of the whole machine and Mevals/s is the aggregate throughput.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(ThroughputConfig))]
public class ThroughputBenchmarks
{
    private const int ChunkSize = 1024;
    private const int Chunks = 1024;               // 1,048,576 evaluations per invocation
    private const int Points = 4096;

    [Params(1, 2, 4, 8, 12, 24)]
    public int Threads { get; set; }

    [Params("Tipper", "Controller49")]
    public string Model { get; set; } = "";

    private FuzzySystem _system = null!;
    private double[] _inputs = null!;
    private ParallelOptions _options = null!;

    [GlobalSetup]
    public void Setup()
    {
        _system = Model == "Tipper" ? Models.Tipper(Integration.Exact) : Models.Controller49(Integration.Exact);
        _inputs = Models.RandomInputs(_system, Points);
        _options = new ParallelOptions { MaxDegreeOfParallelism = Threads };
    }

    private double Chunk(int chunk, double[] outputs, FuzzyWorkspace? workspace)
    {
        int n = _system.Inputs.Count;
        int start = chunk * ChunkSize;
        double acc = 0;
        for (int i = 0; i < ChunkSize; i++)
        {
            int p = (start + i) & (Points - 1);
            var x = _inputs.AsSpan(p * n, n);
            if (workspace is null)
            {
                _system.Evaluate(x, outputs);
            }
            else
            {
                _system.Evaluate(x, outputs, workspace);
            }
            acc += outputs[0];
        }
        return acc;
    }

    [Benchmark(Description = "Pooled workspace: Evaluate(span, span)", OperationsPerInvoke = Chunks * ChunkSize)]
    public void Pooled() =>
        Parallel.For(0, Chunks, _options, () => new double[_system.Outputs.Count], (chunk, _, outputs) =>
        {
            Chunk(chunk, outputs, null);
            return outputs;
        }, static _ => { });

    [Benchmark(Description = "Workspace per task: CreateWorkspace() in localInit", OperationsPerInvoke = Chunks * ChunkSize)]
    public void PerThreadWorkspace() =>
        Parallel.For(0, Chunks, _options, () => (Ws: _system.CreateWorkspace(), Out: new double[_system.Outputs.Count]), (chunk, _, state) =>
        {
            Chunk(chunk, state.Out, state.Ws);
            return state;
        }, static _ => { });
}
