using Lotfi.Tests.Support;

namespace Lotfi.Tests;

[Collection(AllocationSensitive.Name)]
public class HotPathTests
{
    private static double[][] Inputs(int count, int seed)
    {
        var random = new Random(seed);
        return Enumerable.Range(0, count)
            .Select(_ => new[] { 100 * random.NextDouble(), (20 * random.NextDouble()) - 10 })
            .ToArray();
    }

    public static TheoryData<string> AllocationSystems => ["exact", "sampled", "sugeno", "tsukamoto"];

    private static (FuzzySystem System, double[][] Inputs) Create(string kind) => kind switch
    {
        "exact" => (Systems.Rich(), Inputs(256, 1)),
        "sampled" => (Systems.Rich(TNorm.EinsteinProduct, SNorm.AlgebraicSum), Inputs(64, 2)),
        "sugeno" => (FuzzySystem.Sugeno()
            .Input("a", 0, 100, v => v.Ramp("low", 100, 0).Ramp("high", 0, 100))
            .Input("b", -10, 10, v => v.Gaussian("zero", 0, 3))
            .Output("z", -50, 50, v => v.Constant("c", 1).Linear("l", [0.3, -2], 4))
            .Rules("""
                if a is low and b is zero then z is c
                if a is high or b is not zero then z is l with 0.6
                """)
            .Build(), Inputs(256, 3)),
        _ => (FuzzySystem.Tsukamoto()
            .Input("a", 0, 100, v => v.Ramp("low", 100, 0).Ramp("high", 0, 100))
            .Input("b", -10, 10, v => v.Gaussian("zero", 0, 3))
            .Output("z", 0, 10, v => v.Sigmoid("up", 5, 1).ZShape("down", 2, 8))
            .Rules("""
                if a is low and b is zero then z is up
                if a is high then z is down
                """)
            .Build(), Inputs(256, 4)),
    };

    [Theory]
    [MemberData(nameof(AllocationSystems))]
    public void SpanPath_AllocatesNothingAfterWarmUp(string kind)
    {
        var (system, inputs) = Create(kind);
        var workspace = system.CreateWorkspace();
        var outputs = new double[system.Outputs.Count];

        // Warm up: JIT, workspace pool, and buffer capacities for these inputs.
        for (var round = 0; round < 3; round++)
        {
            foreach (var input in inputs)
            {
                system.Evaluate(input, outputs, workspace);
                system.Evaluate(input, outputs);
            }
        }

        var windows = new long[3];
        for (var window = 0; window < windows.Length; window++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var round = 0; round < 10; round++)
            {
                foreach (var input in inputs)
                {
                    system.Evaluate(input, outputs, workspace);
                    system.Evaluate(input, outputs);
                }
            }

            windows[window] = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Assert.True(windows.All(w => w == 0), $"allocated bytes per window: {string.Join(", ", windows)}");
    }

    [Fact]
    public void ParallelEvaluation_EqualsSequential()
    {
        var system = Systems.Rich();
        var inputs = Inputs(20_000, 99);
        var sequential = inputs.Select(i => system.Evaluate(i).Values.ToArray()).ToArray();

        var pooled = new double[inputs.Length][];
        Parallel.For(0, inputs.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(4, Environment.ProcessorCount) }, i =>
        {
            var outputs = new double[2];
            system.Evaluate(inputs[i], outputs);
            pooled[i] = outputs;
        });

        var perThread = new double[inputs.Length][];
        Parallel.For(
            0,
            inputs.Length,
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(4, Environment.ProcessorCount) },
            system.CreateWorkspace,
            (i, _, workspace) =>
            {
                var outputs = new double[2];
                system.Evaluate(inputs[i], outputs, workspace);
                perThread[i] = outputs;
                return workspace;
            },
            _ => { });

        for (var i = 0; i < inputs.Length; i++)
        {
            Assert.Equal(sequential[i], pooled[i]);
            Assert.Equal(sequential[i], perThread[i]);
        }
    }

    [Fact]
    public void ManyOverlappingTerms_StayExact()
    {
        var system = FuzzySystem.Mamdani()
            .Input("x", 0, 1, v =>
            {
                for (var i = 0; i < 30; i++)
                {
                    v.Triangle($"in{i}", (i / 30.0) - 0.5, i / 30.0, (i / 30.0) + 0.5);
                }
            })
            .Output("y", 0, 1, v =>
            {
                for (var i = 0; i < 30; i++)
                {
                    var (a, c) = ((i / 30.0) - 0.4, (i / 30.0) + 0.6);
                    v.Triangle($"out{i}", a, a + ((c - a) * ((i * 7) % 30) / 30.0), c);
                }
            })
            .Rules(string.Join("\n", Enumerable.Range(0, 30).Select(i => $"if x is in{i} then y is out{(i * 11) % 30}")))
            .Build();
        foreach (var x in new[] { 0.1, 0.37, 0.5, 0.92 })
        {
            var set = Reference.AggregatedSet(system, "y", Reference.Activations(system, [x]));
            Assert.Equal(Reference.Centroid(set, 0, 1, 200_000), system.Evaluate([x]).Value, 1e-6);
        }
    }
}
