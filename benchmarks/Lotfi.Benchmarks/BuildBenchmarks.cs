using BenchmarkDotNet.Attributes;

namespace Lotfi.Benchmarks;

/// <summary>Construction cost: the builder chain, <c>Build()</c> and rule parsing.</summary>
[MemoryDiagnoser]
public class BuildBenchmarks
{
    private FuzzySystemBuilder _tipper = null!;
    private FuzzySystemBuilder _tipperMidpoint = null!;
    private FuzzySystemBuilder _controller = null!;
    private string _controllerRules = "";

    [GlobalSetup]
    public void Setup()
    {
        _tipper = Models.TipperBuilder();
        _tipperMidpoint = Models.TipperBuilder(Defuzzifier.Centroid(Integration.Midpoint(1000)));
        _controller = Models.Controller49Builder();
        _controllerRules = Models.Controller49Rules();
    }

    [Benchmark(Description = "Tipper: builder chain + rules + Build() (exact)")]
    public FuzzySystem TipperFullChain() => Models.TipperBuilder().Build();

    [Benchmark(Description = "Tipper: Build() of a prepared builder (exact)")]
    public FuzzySystem TipperBuildOnly() => _tipper.Build();

    [Benchmark(Description = "Tipper: Build() with Midpoint(1000) (tabulates the grid)")]
    public FuzzySystem TipperBuildMidpoint1000() => _tipperMidpoint.Build();

    [Benchmark(Description = "Controller, 49 rules: Build() of a prepared builder")]
    public FuzzySystem Controller49BuildOnly() => _controller.Build();

    [Benchmark(Description = "Parse the 3-rule tipper block")]
    public FuzzySystemBuilder ParseTipperRules() => FuzzySystem.Mamdani().Rules(Models.TipperRules);

    [Benchmark(Description = "Parse a 49-rule block")]
    public FuzzySystemBuilder Parse49Rules() => FuzzySystem.Mamdani().Rules(_controllerRules);

    [Benchmark(Description = "Parse one rule")]
    public FuzzySystemBuilder ParseOneRule() =>
        FuzzySystem.Mamdani().Rule("if service is poor or food is rancid then tip is cheap");
}
