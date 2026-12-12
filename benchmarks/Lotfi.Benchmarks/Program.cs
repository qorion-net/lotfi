using System;
using System.IO;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Running;

namespace Lotfi.Benchmarks;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "accuracy")
        {
            AccuracyReport.Run();
            return 0;
        }
#if LOTFI_COMPARISON
        if (args.Length > 0 && args[0] == "compare-check")
        {
            return Comparison.ComparisonCheck.Run() ? 0 : 1;
        }
#endif
        // BenchmarkDotNet output never goes into the repository: LOTFI_BENCH_ARTIFACTS or the temp directory.
        string artifacts = Environment.GetEnvironmentVariable("LOTFI_BENCH_ARTIFACTS")
            ?? Path.Combine(Path.GetTempPath(), "lotfi-benchmarks");
        var config = DefaultConfig.Instance.WithArtifactsPath(artifacts);
        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args, config);
        return 0;
    }
}
