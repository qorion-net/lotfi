using System;
using System.Threading;
using NUnit.Framework;

namespace Lotfi.Unity.Tests
{
    /// <summary>
    /// A compiled system is immutable and may be evaluated from any thread: concurrent evaluations, through the internal
    /// workspace pool and through per-thread workspaces, must give the sequential results bit for bit.
    /// </summary>
    public sealed class ThreadSafetyTests
    {
        private const int Threads = 8;
        private const int Rounds = 20;

        [TestCase(FuzzyModelFormat.Fll, FuzzyIntegrationMode.Auto)]
        [TestCase(FuzzyModelFormat.Fll, FuzzyIntegrationMode.AsWritten)]
        [TestCase(FuzzyModelFormat.Fis, FuzzyIntegrationMode.AsWritten)]
        public void ConcurrentEvaluationEqualsSequential(FuzzyModelFormat format, FuzzyIntegrationMode mode)
        {
            var asset = FuzzySystemAsset.Create(format == FuzzyModelFormat.Fis ? TestModels.TipperFis : TestModels.TipperFll, format, mode);
            try
            {
                // The asset is a Unity object: read the system on the main thread, then share only the system.
                var system = asset.System;
                var cases = Grid(24);
                var expected = new double[cases.Length];
                for (var c = 0; c < cases.Length; c++)
                {
                    expected[c] = system.Evaluate(cases[c])[0];
                }

                var mismatches = 0;
                Exception failure = null;
                var threads = new Thread[Threads];
                for (var t = 0; t < threads.Length; t++)
                {
                    var ownWorkspace = t % 2 == 0;
                    var offset = t * 7;
                    threads[t] = new Thread(() =>
                    {
                        try
                        {
                            var workspace = ownWorkspace ? system.CreateWorkspace() : null;
                            var outputs = new double[1];
                            for (var round = 0; round < Rounds; round++)
                            {
                                for (var n = 0; n < cases.Length; n++)
                                {
                                    var c = (n + offset) % cases.Length;
                                    if (workspace != null)
                                    {
                                        system.Evaluate(cases[c], outputs, workspace);
                                    }
                                    else
                                    {
                                        system.Evaluate(cases[c], outputs);
                                    }

                                    if (BitConverter.DoubleToInt64Bits(outputs[0]) != BitConverter.DoubleToInt64Bits(expected[c]))
                                    {
                                        Interlocked.Increment(ref mismatches);
                                    }
                                }
                            }
                        }
                        catch (Exception exception)
                        {
                            Interlocked.CompareExchange(ref failure, exception, null);
                        }
                    });
                }

                foreach (var thread in threads)
                {
                    thread.Start();
                }

                foreach (var thread in threads)
                {
                    Assert.That(thread.Join(TimeSpan.FromSeconds(60)), Is.True, "a worker thread did not finish");
                }

                Assert.That(failure, Is.Null, failure?.ToString());
                Assert.That(mismatches, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }

        private static double[][] Grid(int steps)
        {
            var cases = new double[steps * steps][];
            for (var i = 0; i < steps; i++)
            {
                for (var j = 0; j < steps; j++)
                {
                    cases[(i * steps) + j] = new[] { 10.0 * i / (steps - 1), 10.0 * j / (steps - 1) };
                }
            }

            return cases;
        }
    }
}
