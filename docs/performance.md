# Performance

## The hot path

```csharp
FuzzyWorkspace workspace = system.CreateWorkspace();        // once per thread
double[] inputs = new double[system.Inputs.Count];
double[] outputs = new double[system.Outputs.Count];

inputs[system.Inputs.IndexOf("service")] = 3.0;               // look indices up once, not per call
inputs[system.Inputs.IndexOf("food")] = 8.0;
system.Evaluate(inputs, outputs, workspace);                  // allocates nothing
Console.WriteLine($"{outputs[0]:F6}");
```

```text
18.005891
```

| Overload | Allocates per call | Notes |
|---|---|---|
| `Evaluate(ReadOnlySpan<double>, Span<double>, FuzzyWorkspace)` | nothing | fastest; the workspace serves one thread at a time |
| `Evaluate(ReadOnlySpan<double>, Span<double>)` | nothing at steady state | rents a workspace from the system's internal pool |
| `Evaluate(ReadOnlySpan<double>)`, `Evaluate(params double[])` | the result's array | returns a `FuzzyResult` |
| `Evaluate(params (string, double)[])`, `Evaluate(IReadOnlyDictionary<string, double>)` | the result and the name mapping | most readable |
| `Explain(...)` | the whole trace | for tools and debugging |

Span lengths and input order: [calling conventions](inference.md#calling-conventions). A test asserts that both span
overloads allocate zero bytes after warm-up (`GC.GetAllocatedBytesForCurrentThread`), for exact and sampled Mamdani
outputs and for Sugeno and Tsukamoto systems.

## Threads

- A `FuzzySystem` is deeply immutable after `Build()`; share one instance between any number of threads.
- A `FuzzyWorkspace` holds the scratch buffers of one evaluation and is not thread-safe. Give each thread (or task, or
  job) its own, created by the same system; a workspace from another system is rejected.
- The pooled overload (`Evaluate(inputs, outputs)` without a workspace) is safe from any thread. Each system owns
  `clamp(2 × processor count, 4, 128)` lazily created workspace slots, each claimed by compare-and-swap. A thread first
  tries the slot it used last (a weak per-thread hint, so a dropped system is never kept alive). Re-entrant evaluation
  (a `Custom` term that evaluates a system) claims another slot; when all are busy, a temporary workspace serves that
  call.

Explicit workspaces in a parallel loop:

```csharp
using Lotfi;

FuzzySystem system = FuzzySystem.FromFll(File.ReadAllText("tipper.fll"),
    new Lotfi.IO.FllReadOptions { Integration = Integration.Auto });

const int n = 100_000;
double[] tips = new double[n];
Parallel.For(0, n,
    () => (Workspace: system.CreateWorkspace(), Inputs: new double[2], Outputs: new double[1]),
    (i, _, local) =>
    {
        local.Inputs[0] = (i % 101) / 10.0;          // service 0..10
        local.Inputs[1] = (i / 101 % 101) / 10.0;    // food 0..10
        system.Evaluate(local.Inputs, local.Outputs, local.Workspace);
        tips[i] = local.Outputs[0];
        return local;
    },
    _ => { });

Console.WriteLine($"{tips[0]:F4} {tips[8110]:F4} {tips[n - 1]:F4}");   // (0, 0), (3, 8), (0.9, 8.1)
```

```text
5.0766 18.0059 14.0351
```

## Measurements

<!-- benchmarks:begin (source: benchmarks/README.md; regenerate that file, then copy the rows below) -->
BenchmarkDotNet 0.15.8, AMD Ryzen 9 7900X (12 cores, 24 threads), Windows 11, .NET 10.0.12, 2026-11-29, reduced job
(`--job short`, 8 warm-up and 12 measured iterations). Indicative of relative cost, not portable absolutes; the
[benchmark README](../benchmarks/README.md) has every table with its error columns.

| One evaluation, span API with workspace | Mean | Allocated |
|---|---:|---:|
| Mamdani tipper (2 inputs, 3 rules, exact) | 432.08 ns | 0 B |
| Mamdani game AI (3 inputs × 3 terms, 2 outputs, 15 rules, exact) | 465.31 ns | 0 B |
| Mamdani controller (2 inputs × 7 terms, 49 rules, exact) | 637.12 ns | 0 B |
| Sugeno tipper, constant consequents | 45.63 ns | 0 B |
| Sugeno tipper, linear consequents | 50.86 ns | 0 B |
| Tsukamoto tipper | 68.58 ns | 0 B |

| Exact vs sampled (mean per evaluation) | Exact | Midpoint(100) | Midpoint(1000) | Riemann(101) | Trapezoid(1001) |
|---|---:|---:|---:|---:|---:|
| Tipper | 420.7 ns | 556.0 ns | 5,294.6 ns | 558.0 ns | 6,551.8 ns |
| Game AI | 464.9 ns | 896.8 ns | 7,773.0 ns | 911.6 ns | 9,580.7 ns |
| Controller, 49 rules | 624.7 ns | 843.6 ns | 5,181.4 ns | 786.7 ns | 6,185.2 ns |

| Multi-threaded, tipper | 1 thread | 8 threads | 24 threads |
|---|---:|---:|---:|
| One workspace per task | 2.89 M evals/s | 16.74 M evals/s | 28.55 M evals/s |
| Pooled overload | 2.74 M evals/s | 17.30 M evals/s | 29.10 M evals/s |

| Convenience cost, tipper | Mean | Allocated |
|---|---:|---:|
| `Evaluate(("service", x), ("food", y))["tip"]` | 414.5 ns | 192 B |
| `Evaluate(ReadOnlySpan<double>)` → `FuzzyResult` | 353.1 ns | 32 B |
| `Evaluate(span, span)`, pooled workspace | 338.2 ns | 0 B |
| `Evaluate(span, span, workspace)` | 336.5 ns | 0 B |

`Build()` of the tipper took about 4 µs (7 µs including the builder chain and rule parsing), and 26.6 µs for the
49-rule controller.
<!-- benchmarks:end -->

- Each table comes from a separate benchmark class with its own random inputs: compare rows within a table, not
  across tables (the tipper is 337 ns in one and 432 ns in another).
- Both multi-threaded variants scaled up to 24 threads in this run, sub-linearly
  ([section 5](../benchmarks/README.md#5-multi-threaded-throughput)).

### Other .NET libraries

An opt-in comparison, run only after a numerical check that each library and the matching Lotfi configuration agree
on the same triangle/trapezoid tipper:

| Library | Result |
|---|---|
| Accord.Fuzzy 3.8.0 (Mamdani, centroid; samples in single precision) | Lotfi with the same scheme: 481 ns vs 3,045 ns at 100 intervals; Lotfi exact: 220 ns |
| Imagibee.Fuzzy 5.1.1 (zero-order Sugeno) | **Imagibee.Fuzzy was faster**: 22.8 ns vs 37.8 ns; it allocates 88 B per evaluation, Lotfi nothing; its scope is much smaller |
| FLS 1.1.6 | Checked, not timed: a fresh engine agreed with Lotfi, a reused one did not reproduce its own fresh results, and timing a new engine per evaluation would measure construction |

Method, caveats, and the candidates excluded by licence (GPL, AGPL): [benchmark README](../benchmarks/README.md),
section 6. Commands to reproduce: [How to run](../benchmarks/README.md#how-to-run).

## Tips

- Build once, evaluate many times: `Build()` validates, compiles and (for sampled schemes) tabulates the terms.
- Look positions up once (`Inputs.IndexOf(name)`), then use the span overloads.
- Prefer exact integration: in these measurements it was faster and more accurate than every sampled scheme. Use a
  sampled scheme only to reproduce another tool.
- In parallel code, give each thread its own workspace; the pooled overload is the convenient alternative.
- No need to merge rules that conclude the same term by hand: with `Maximum` aggregation and an exact implication,
  the pipeline merges them at no accuracy cost ([details](defuzzification.md#piecewise-linear-sets)).
- No reflection on the evaluation path and no run-time code generation. The `net8.0`/`net10.0` builds are marked
  trimmable and AOT-compatible (the analyzers report no warnings); Unity uses the `netstandard2.1` build with IL2CPP.
