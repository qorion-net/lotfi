using System.Diagnostics;
using System.Runtime.CompilerServices;
using Lotfi.Tests.Support;

namespace Lotfi.Tests;

/// <summary>
/// The workspace pool behind <c>Evaluate(ReadOnlySpan, Span)</c>: allocation-free at steady state (also when a thread
/// alternates between systems), re-entrant, never sharing a workspace between threads, and never keeping a dropped
/// system alive.
/// </summary>
[Collection(AllocationSensitive.Name)]
public class WorkspacePoolTests
{
    private static FuzzySystem Random(int seed, int rules = 30)
    {
        var random = new Random(seed);
        var builder = FuzzySystem.Mamdani()
            .Input("a", 0, 1, v => v.Triangle("lo", 0, 0, 0.6).Triangle("mid", 0.2, 0.5, 0.8).Triangle("hi", 0.4, 1, 1))
            .Input("b", 0, 1, v => v.Triangle("lo", 0, 0, 0.6).Triangle("mid", 0.2, 0.5, 0.8).Triangle("hi", 0.4, 1, 1))
            .Output("y", 0, 100, v =>
            {
                for (var t = 0; t < 8; t++)
                {
                    var c = random.NextDouble() * 100;
                    v.Trapezoid("t" + t, c - 20, c - (5 * random.NextDouble()), c + (5 * random.NextDouble()), c + 20);
                }
            });
        string[] names = ["lo", "mid", "hi"];
        for (var r = 0; r < rules; r++)
        {
            builder.Rule($"if a is {names[random.Next(3)]} and b is {names[random.Next(3)]} then y is t{random.Next(8)}");
        }

        return builder.Build();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference EvaluateAndDrop()
    {
        var system = FuzzySystem.Mamdani()
            .Input("a", 0, 1, v => v.Ramp("up", 0, 1))
            .Output("y", 0, 1, v => v.Triangle("l", 0, 0, 1).Defuzzifier(Defuzzifier.Centroid(Integration.Midpoint(100_000))))
            .Rule("if a is up then y is l")
            .Build();
        system.Evaluate([0.5], new double[1]);
        return new WeakReference(system);
    }

    [Fact]
    public void DroppedSystem_IsCollectable_AfterPooledEvaluation()
    {
        var weak = EvaluateAndDrop();
        for (var i = 0; i < 3 && weak.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        Assert.False(weak.IsAlive, "the workspace pool keeps a dropped system alive");
    }

    [Fact]
    public void AlternatingSystems_OnOneThread_AllocateNothing()
    {
        var systems = Enumerable.Range(0, 3).Select(s => Random(s)).ToArray();
        double[] inputs = [0.3, 0.7];
        var outputs = new double[1];
        for (var round = 0; round < 2000; round++)
        {
            systems[round % systems.Length].Evaluate(inputs, outputs);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var round = 0; round < 3000; round++)
        {
            systems[round % systems.Length].Evaluate(inputs, outputs);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>A custom input term that evaluates another system and (once) the same system through the pool.</summary>
    private static FuzzySystem Reentrant(FuzzySystem inner)
    {
        FuzzySystem? self = null;
        self = FuzzySystem.Mamdani()
            .Input("a", 0, 1, v => v.Custom("odd", x =>
            {
                Span<double> o = stackalloc double[1];
                inner.Evaluate([x, 1 - x], o);
                if (x > 0.5)
                {
                    self!.Evaluate([x / 3], o);
                }

                return o[0] / 100.0;
            }).Ramp("up", 0, 1))
            .Output("y", 0, 1, v => v.Triangle("l", 0, 0, 1).Triangle("h", 0, 1, 1))
            .Rules("""
                if a is odd then y is l
                if a is up then y is h
                """)
            .Build();
        return self;
    }

    [Fact]
    public void ReentrantEvaluation_UsesSeparateWorkspaces()
    {
        var inner = Random(1);
        var system = Reentrant(inner);
        var workspace = system.CreateWorkspace();
        for (var i = 0; i <= 64; i++)
        {
            double[] x = [i / 64.0];
            var expected = new double[1];
            var actual = new double[1];
            system.Evaluate(x, expected, workspace);
            system.Evaluate(x, actual);
            Assert.Equal(expected[0], actual[0]);
        }
    }

    /// <summary>A scaled-down version of the review's stress test (40 systems × 64 threads, tens of millions of evaluations).</summary>
    [Fact]
    public void ManyThreadsAndSystems_MatchSequentialResults()
    {
        var systems = Enumerable.Range(0, 12).Select(s => Random(100 + s)).ToList();
        systems.Add(Reentrant(systems[0]));
        var all = systems.ToArray();

        const int grid = 32;
        var expected = new double[all.Length][];
        for (var s = 0; s < all.Length; s++)
        {
            var workspace = all[s].CreateWorkspace();
            expected[s] = new double[grid * grid];
            for (var i = 0; i < grid * grid; i++)
            {
                double[] o = [0];
                all[s].Evaluate(Point(all[s], i), o, workspace);
                expected[s][i] = o[0];
            }
        }

        long evaluations = 0, mismatches = 0, exceptions = 0;
        var stop = Stopwatch.StartNew();
        var threads = Enumerable.Range(0, Math.Max(16, 2 * Environment.ProcessorCount)).Select(t => new Thread(() =>
        {
            var random = new Random(t * 7919);
            double[] o = [0];
            long local = 0, bad = 0;
            while (stop.Elapsed.TotalSeconds < 1.5)
            {
                var s = random.Next(100) < 5 ? all.Length - 1 : random.Next(all.Length - 1);
                var i = random.Next(grid * grid);
                var point = Point(all[s], i);
                try
                {
                    for (var k = 1 + random.Next(4); k > 0; k--)
                    {
                        all[s].Evaluate(point, o);
                        local++;
                        bad += BitConverter.DoubleToInt64Bits(o[0]) == BitConverter.DoubleToInt64Bits(expected[s][i]) ? 0 : 1;
                    }
                }
                catch (Exception)
                {
                    Interlocked.Increment(ref exceptions);
                }
            }

            Interlocked.Add(ref evaluations, local);
            Interlocked.Add(ref mismatches, bad);
        })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());

        Assert.Equal(0, exceptions);
        Assert.Equal(0, mismatches);
        Assert.True(evaluations > 10_000, $"only {evaluations} evaluations");
    }

    private static double[] Point(FuzzySystem system, int i)
    {
        const int grid = 32;
        return system.Inputs.Count == 2 ? [i / grid / (grid - 1.0), i % grid / (grid - 1.0)] : [i % grid / (grid - 1.0)];
    }
}
