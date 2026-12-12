# Lotfi benchmarks

BenchmarkDotNet suite (`benchmarks/Lotfi.Benchmarks`, net10.0) plus two console modes. All numbers come from **one
machine on one day**: indicative of relative cost, not portable absolutes.

## Environment

```text
BenchmarkDotNet v0.15.8, Windows 11 (10.0.26200.9974/25H2/2025Update/HudsonValley2)
AMD Ryzen 9 7900X 4.70GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 10.0.401
  .NET 10.0.12 (10.0.12, 10.0.1226.42308), X64 RyuJIT x86-64-v4   (Non-concurrent Workstation GC)
```

- Date: 2026-11-29, Windows "High performance" power plan (set by BenchmarkDotNet).
- Job: `--job short --launchCount 1 --warmupCount 8 --iterationCount 12` (one process launch, 8 warm-up and 12
  measured iterations per benchmark), a reduced job that keeps the total runtime near 22 minutes. The `Error` columns
  are the 99.9 % confidence half-interval of those 12 iterations only. For publication-grade numbers, drop the job
  options (default job) and expect a much longer run.
- The accuracy report, the five benchmark classes, `compare-check` and the comparison benchmarks ran one after another
  in separate invocations with the commands below, with no other builds running.
- One operation is one evaluation unless stated. Every input set is pseudo-random with a fixed seed and spread over
  the input ranges.

## How to run

From `benchmarks/Lotfi.Benchmarks`. BenchmarkDotNet writes to `LOTFI_BENCH_ARTIFACTS` (default:
`%TEMP%/lotfi-benchmarks`), never to the repository; pass a private `--artifacts-path` for the build output.

```powershell
$env:LOTFI_BENCH_ARTIFACTS = "<scratch>\bdn"
# one class at a time (the filter is a glob over the full type name)
foreach ($c in 'EvaluationBenchmarks','DefuzzificationBenchmarks','ApiOverheadBenchmarks','BuildBenchmarks','ThroughputBenchmarks') {
  dotnet run -c Release --artifacts-path "<scratch>" -- --filter "Lotfi.Benchmarks.$c*" `
    --job short --launchCount 1 --warmupCount 8 --iterationCount 12 --exporters github
}

# accuracy of the sampled schemes (console mode, not a benchmark)
dotnet run -c Release --artifacts-path "<scratch>" -- accuracy

# opt-in comparison with other libraries (restores their packages; set as an environment variable so that
# BenchmarkDotNet's own build sees it too)
$env:LotfiComparison = "true"
dotnet run -c Release --artifacts-path "<scratch>" -- compare-check          # numerical verification first
dotnet run -c Release --artifacts-path "<scratch>" -- --filter "Lotfi.Benchmarks.Comparison.*" `
    --job short --launchCount 1 --warmupCount 8 --iterationCount 12 --exporters github
```

Markdown tables land in `<LOTFI_BENCH_ARTIFACTS>/results/*-report-github.md`; paste them over the tables below. Use
the per-class filters: `--filter "*"` ran only one class in this setup.

## What is measured

| Class | Question | Notes |
|---|---|---|
| `EvaluationBenchmarks` | What does one evaluation cost on the span hot path? | Explicit workspace, `Integration.Exact` for the Mamdani systems. |
| `DefuzzificationBenchmarks` | Exact vs sampled defuzzification: time. | Same system, same inputs, five schemes, three models. |
| `accuracy` console mode | Exact vs sampled: error. | Max / mean absolute error of each sampled scheme against `Exact` over an input grid. |
| `ApiOverheadBenchmarks` | What does the convenience API cost over the span overloads? | SPEC tipper. |
| `BuildBenchmarks` | Cost of `Build()` and of parsing rules. | |
| `ThroughputBenchmarks` | Multi-threaded evaluations per second. | `Parallel.For` over one shared system; one op = one evaluation, `Mevals/s` = aggregate millions of evaluations per second. |
| `Comparison/*` (opt-in) | Cost against other .NET fuzzy libraries on the same model. | Only after `compare-check` agrees numerically. |

Systems (`Models.cs`):

- **Tipper**: SPEC section 2.1 (Gaussian service terms, trapezoid food terms, triangular outputs, 3 rules).
- **GameAi**: 3 inputs x 3 terms (trapezoids, triangles, one Gaussian), 2 outputs x 3 triangular terms, 15 rules.
- **Controller49**: 2 inputs x 7 triangular terms, 1 output x 7 terms, 49 rules.
- **Sugeno** (constant and linear consequents) and **Tsukamoto** (Z-shape, sigmoid, S-shape consequents): the tipper's inputs and rules.

## 1. Evaluation cost (span path, explicit workspace)

| Method                                                     | Mean      | Error     | StdDev    | Allocated |
|----------------------------------------------------------- |----------:|----------:|----------:|----------:|
| Mamdani tipper (2 in, 3 rules, exact)                      | 432.08 ns |  4.456 ns |  3.479 ns |         - |
| Mamdani game AI (3 in x 3 terms, 2 out, 15 rules, exact)  | 465.31 ns |  5.718 ns |  4.465 ns |         - |
| Mamdani controller (2 in x 7 terms, 49 rules, exact)       | 637.12 ns | 15.939 ns | 12.444 ns |         - |
| Sugeno tipper, constant consequents                        |  45.63 ns |  0.786 ns |  0.614 ns |         - |
| Sugeno tipper, linear consequents                          |  50.86 ns |  1.095 ns |  0.855 ns |         - |
| Tsukamoto tipper (Z-shape / sigmoid / S-shape)             |  68.58 ns |  1.328 ns |  1.037 ns |         - |

`Allocated` is `-` (zero bytes per operation) on every row.

## 2. Exact vs sampled defuzzification

### Time (span path, explicit workspace; 64 pseudo-random inputs per invocation, mean per evaluation)

| Model        | Exact    | Midpoint(100) | Midpoint(1000) | Riemann(101) | Trapezoid(1001) |
|--------------|---------:|--------------:|---------------:|-------------:|----------------:|
| Tipper       | 420.7 ns |      556.0 ns |     5,294.6 ns |     558.0 ns |      6,551.8 ns |
| GameAi       | 464.9 ns |      896.8 ns |     7,773.0 ns |     911.6 ns |      9,580.7 ns |
| Controller49 | 624.7 ns |      843.6 ns |     5,181.4 ns |     786.7 ns |      6,185.2 ns |

Allocated: `-` on all 15 rows. Full table with Error / StdDev:

| Method   | Model        | Scheme          | Mean       | Error     | StdDev    | Allocated |
|--------- |------------- |---------------- |-----------:|----------:|----------:|----------:|
| Evaluate | Controller49 | Exact           |   624.7 ns |  12.40 ns |   9.68 ns |         - |
| Evaluate | Controller49 | Midpoint(100)   |   843.6 ns |  63.75 ns |  49.77 ns |         - |
| Evaluate | Controller49 | Midpoint(1000)  | 5,181.4 ns |  71.60 ns |  51.77 ns |         - |
| Evaluate | Controller49 | Riemann(101)    |   786.7 ns |  15.16 ns |  11.84 ns |         - |
| Evaluate | Controller49 | Trapezoid(1001) | 6,185.2 ns |  95.64 ns |  74.67 ns |         - |
| Evaluate | GameAi       | Exact           |   464.9 ns |   8.37 ns |   6.05 ns |         - |
| Evaluate | GameAi       | Midpoint(100)   |   896.8 ns |  15.42 ns |  11.15 ns |         - |
| Evaluate | GameAi       | Midpoint(1000)  | 7,773.0 ns | 128.17 ns |  92.68 ns |         - |
| Evaluate | GameAi       | Riemann(101)    |   911.6 ns |  11.66 ns |   9.10 ns |         - |
| Evaluate | GameAi       | Trapezoid(1001) | 9,580.7 ns | 180.52 ns | 140.94 ns |         - |
| Evaluate | Tipper       | Exact           |   420.7 ns |  10.54 ns |   8.23 ns |         - |
| Evaluate | Tipper       | Midpoint(100)   |   556.0 ns |   8.37 ns |   6.53 ns |         - |
| Evaluate | Tipper       | Midpoint(1000)  | 5,294.6 ns |  98.74 ns |  71.40 ns |         - |
| Evaluate | Tipper       | Riemann(101)    |   558.0 ns |  17.24 ns |  13.46 ns |         - |
| Evaluate | Tipper       | Trapezoid(1001) | 6,551.8 ns | 109.36 ns |  79.07 ns |         - |

`Exact` was the fastest scheme on all three models, including against the coarsest grids (Midpoint(100),
Riemann(101)).

### Accuracy (console mode `accuracy`: error of each sampled scheme against `Integration.Exact`)

Deviation of each sampled scheme from the exact result, in output units, over a regular input grid (sizes in the
headings). `Exact` is the reference, so it has no row.

**Tipper (101 x 101 grid)**

| Output (range) | Scheme | Max abs error | Mean abs error | Max error / range |
|---|---|---:|---:|---:|
| tip [0, 30] | Midpoint(100) | 7.14E-003 | 1.85E-003 | 0.0238 % |
| tip [0, 30] | Midpoint(1000) | 5.96E-005 | 2.07E-005 | 0.0002 % |
| tip [0, 30] | Riemann(101) | 9.51E-003 | 2.70E-003 | 0.0317 % |
| tip [0, 30] | Trapezoid(1001) | 9.57E-005 | 2.98E-005 | 0.0003 % |

**Game AI (21 x 21 x 21 grid)**

| Output (range) | Scheme | Max abs error | Mean abs error | Max error / range |
|---|---|---:|---:|---:|
| aggression [0, 1] | Midpoint(100) | 1.43E-004 | 2.85E-005 | 0.0143 % |
| speed [0, 10] | Midpoint(100) | 7.23E-004 | 1.06E-004 | 0.0072 % |
| aggression [0, 1] | Midpoint(1000) | 2.22E-006 | 3.13E-007 | 0.0002 % |
| speed [0, 10] | Midpoint(1000) | 3.76E-006 | 1.12E-006 | 0.0000 % |
| aggression [0, 1] | Riemann(101) | 4.47E-003 | 2.32E-003 | 0.4471 % |
| speed [0, 10] | Riemann(101) | 4.08E-002 | 1.52E-002 | 0.4078 % |
| aggression [0, 1] | Trapezoid(1001) | 2.95E-006 | 2.74E-007 | 0.0003 % |
| speed [0, 10] | Trapezoid(1001) | 5.02E-006 | 3.77E-007 | 0.0001 % |

**Controller, 49 rules (61 x 61 grid)**

| Output (range) | Scheme | Max abs error | Mean abs error | Max error / range |
|---|---|---:|---:|---:|
| u [-1, 1] | Midpoint(100) | 2.63E-004 | 7.70E-005 | 0.0132 % |
| u [-1, 1] | Midpoint(1000) | 2.64E-006 | 7.63E-007 | 0.0001 % |
| u [-1, 1] | Riemann(101) | 1.05E-002 | 2.76E-003 | 0.5250 % |
| u [-1, 1] | Trapezoid(1001) | 5.20E-006 | 1.67E-006 | 0.0003 % |

Together: on these systems the sampled schemes are within about 1e-2 (100/101 samples) or 1e-4 (1000/1001 samples)
output units of the exact value, and cost 1.3x to 2.0x or 8x to 21x the exact time. They exist to reproduce other
tools bit for bit; here they never beat the exact pipeline on either axis.

## 3. Convenience API overhead (SPEC tipper, exact)

| Method                                                | Mean     | Error    | StdDev   | Gen0   | Allocated |
|------------------------------------------------------ |---------:|---------:|---------:|-------:|----------:|
| `Evaluate(("service", x), ("food", y))["tip"]`        | 414.5 ns |  9.49 ns |  7.41 ns | 0.0114 |     192 B |
| `Evaluate(ReadOnlySpan<double>) -> FuzzyResult`       | 353.1 ns |  6.85 ns |  5.35 ns | 0.0019 |      32 B |
| `Evaluate(span, span)`, pooled workspace              | 338.2 ns |  4.61 ns |  3.60 ns |      - |         - |
| `Evaluate(span, span, workspace)`, explicit workspace | 336.5 ns |  2.30 ns |  1.52 ns |      - |         - |

- The tipper here (~337 ns) differs from the 421 / 432 ns of sections 1 and 2 because this class uses its own random
  inputs; compare rows within a table, not across tables.
- The pooled and explicit-workspace overloads are within 2 ns of each other on one thread.

## 4. Build and parse cost

| Method                                                     | Mean        | Error     | StdDev    | Gen0   | Gen1   | Allocated |
|----------------------------------------------------------- |------------:|----------:|----------:|-------:|-------:|----------:|
| Tipper: builder chain + rules + Build() (exact)            |  6,814.0 ns | 163.26 ns | 127.46 ns | 1.6327 | 0.0381 |   26.7 KB |
| Tipper: Build() of a prepared builder (exact)              |  4,033.6 ns |  95.73 ns |  69.22 ns | 0.9155 | 0.0153 |  14.98 KB |
| Tipper: Build() with Midpoint(1000) (tabulates the grid)   | 14,547.3 ns | 591.60 ns | 461.88 ns | 2.7161 | 0.0916 |  44.39 KB |
| Controller, 49 rules: Build() of a prepared builder        | 26,591.0 ns | 669.07 ns | 522.37 ns | 4.9438 | 0.4883 |  81.02 KB |
| Parse the 3-rule tipper block                              |  1,530.5 ns |  37.15 ns |  29.00 ns | 0.4997 | 0.0057 |   8.18 KB |
| Parse a 49-rule block                                      | 23,811.8 ns | 510.80 ns | 398.80 ns | 8.1177 | 0.9766 | 132.95 KB |
| Parse one rule                                             |    546.2 ns |  12.66 ns |   9.89 ns | 0.1879 | 0.0010 |   3.07 KB |

`Rules(...)`/`Rule(...)` parse eagerly; `Build()` resolves names and compiles. "Parse" is
`FuzzySystem.Mamdani().Rules(text)`, including creating the builder.

## 5. Multi-threaded throughput

- `Parallel.For` over 1,048,576 evaluations per invocation (1024 chunks of 1024) on one shared system.
- "Pooled" calls `Evaluate(span, span)`, renting a workspace from the internal pool on every call; "per task" calls
  `CreateWorkspace()` in `localInit` and passes it to `Evaluate(span, span, workspace)`.
- `Threads` is `MaxDegreeOfParallelism` (12 physical / 24 logical cores); `Mevals/s` is 1000 / mean ns per evaluation.

| Model        | Threads | Pooled: mean / eval | Pooled: Mevals/s | Per-task workspace: mean / eval | Per-task: Mevals/s |
|--------------|--------:|--------------------:|-----------------:|--------------------------------:|-------------------:|
| Tipper       |   1 | 364.31 ns | 2.74 | 345.64 ns | 2.89 |
| Tipper       |   2 | 179.38 ns | 5.57 | 187.20 ns | 5.34 |
| Tipper       |   4 | 102.25 ns | 9.78 | 102.31 ns | 9.77 |
| Tipper       |   8 |  57.81 ns | 17.30 |  59.74 ns | 16.74 |
| Tipper       |  12 |  46.01 ns | 21.73 |  46.32 ns | 21.59 |
| Tipper       |  24 |  34.36 ns | 29.10 |  35.03 ns | 28.55 |
| Controller49 |   1 | 610.05 ns | 1.64 | 601.05 ns | 1.66 |
| Controller49 |   2 | 317.04 ns | 3.15 | 307.77 ns | 3.25 |
| Controller49 |   4 | 168.98 ns | 5.92 | 164.64 ns | 6.07 |
| Controller49 |   8 | 111.51 ns | 8.97 | 103.80 ns | 9.63 |
| Controller49 |  12 |  81.08 ns | 12.33 |  75.42 ns | 13.26 |
| Controller49 |  24 |  57.59 ns | 17.36 |  55.14 ns | 18.14 |

- Allocated: `-` on every row.
- Both variants scale: throughput rose monotonically from 1 to 24 threads, from 2.74 to 29.10 Mevals/s (Tipper,
  pooled) and from 1.64 to 17.36 Mevals/s (Controller49, pooled).
- Pooled and per-task agree within 8 % at every thread count (largest gap: Controller49, 12 threads, 12.33 vs 13.26
  Mevals/s, 7.5 %); per-task is ahead on every Controller49 row.
- Scaling is sub-linear, as expected for 12 physical cores with 24 hardware threads: for the Tipper, 24 threads give
  10.6x (pooled) and 9.9x (per-task) the 1-thread throughput.

## 6. Comparison with other .NET fuzzy libraries

### Candidates considered

From a NuGet search ("fuzzy logic", "mamdani", "fuzzy inference", ...):

| Package | Outcome |
|---|---|
| `Accord.Fuzzy` 3.8.0 (1.1M downloads) | **Compared** (Mamdani, centroid). |
| `Imagibee.Fuzzy` 5.1.1 (net10.0 target) | **Compared** (zero-order Sugeno only: its output is a weighted average of constants). |
| `FLS` 1.1.6 (Fuzzy Logic Sharp) | **Verified numerically, not benchmarked** - see below. |
| `FuzzyLogicLibrary` 1.2.0 / `OpenRA-FuzzyLogicLibrary` | Not used: GPL-2.0 licence. |
| `Zadeh.NET` 1.5.0 | Not used: AGPL-3.0 / commercial licence. |
| `portable.aforge.fuzzy`, `portable.accord.fuzzy` | Not evaluated: old ports of the same design as `Accord.Fuzzy`. |
| `AI.Fuzzy` 4.0.0 (374 downloads), `cs-fuzzy-logic` 1.0.1 (targets .NET Core 1.1) | Not evaluated: tiny usage / very old target. |

### The common model

Triangles and trapezoids only (the shapes every library supports), with no vertical edges, so every library sees
identical memberships. Defined in `Comparison/ComparisonModels.cs`:

- `service`: poor Tri(-5,0,5), good Tri(0,5,10), excellent Tri(5,10,15);
- `food`: rancid Trap(-3,0,1,3), delicious Trap(7,9,10,13);
- `tip` [0,30]: cheap/average/generous Tri(0,5,10)/(10,15,20)/(20,25,30) (Sugeno constants 5 / 15 / 25);
- the three tipper rules; min / max operators.

### Numerical verification (`compare-check`, 21 x 21 grid, 441 points; output of this run)

```text
  OK   Accord.Fuzzy CentroidDefuzzifier(100) vs Lotfi Riemann(101) [min implication, unbounded-sum aggregation]: max |diff| = 2.31E-005 (tolerance 1E-003)
      for context: Accord vs Lotfi Exact (same model) 7.89E-003
  OK   Accord.Fuzzy CentroidDefuzzifier(1000) vs Lotfi Riemann(1001) [min implication, unbounded-sum aggregation]: max |diff| = 2.00E-004 (tolerance 1E-003)
      for context: Accord vs Lotfi Exact (same model) 2.45E-004
  OK   FLS sampled CoG, fresh engine per evaluation, vs Lotfi Riemann(31) [product implication, max aggregation]: max |diff| = 0.00E+000 (tolerance 1E-009)
  INFO FLS engine REUSED across the same 441 points (row-major order): 406 points differ from Lotfi by more than 1e-9, max |diff| = 1.00E+001
  INFO FLS default CoG (closed-form shortcut for trapezoid/triangle consequents), fresh engine, vs Lotfi Exact [product / max]: max |diff| = 1.78E-015 (equal here only because the consequent sets do not overlap)
  OK   Imagibee.Fuzzy Defuzzify vs Lotfi Sugeno [min / max, weighted average]: max |diff| = 0.00E+000 (tolerance 1E-012)
```

Matching Lotfi configurations, determined by inspecting the published assemblies and confirmed by the numbers above:

- **Accord.Fuzzy**: single precision; `CentroidDefuzzifier(N)` sums the clipped output sets of all rules (unbounded-sum
  aggregation, which coincides with max here because the output sets only touch where they are zero) over a left
  Riemann sum with N equal steps. Lotfi: `Implication(Minimum)`, `Aggregation(UnboundedSum)`, `Riemann(N+1)`.
  - The 2e-4 difference at N = 1000 is within the single-precision tolerance (1e-3); it is consistent with float
    accumulation, which was not isolated.
  - Accord's labels must lie inside their variable's range, so its input variables span the label hull ([-5, 15],
    [-3, 13]); inputs are still sampled in [0, 10].
- **FLS**: its sampled routine uses an integer grid over the output range, product scaling of the consequent and max
  aggregation. Lotfi: `Implication(AlgebraicProduct)`, `Aggregation(Maximum)`, `Riemann(31)` on [0, 30].
- **Imagibee.Fuzzy**: min / max with a weighted average of constants. Lotfi: Sugeno with `And(Minimum)`, `Or(Maximum)`.

**Why FLS is not timed.** A *fresh* FLS engine agrees with Lotfi (0 for its sampled routine, 1.8e-15 for its default
closed-form routine against Lotfi Exact). A *reused* one does not: in FLS 1.1.6 the consequent's `PremiseModifier`
setter only accepts larger values, while `FuzzyEngine.Defuzzify` "resets" it by assigning 0. The state is never
cleared, so earlier evaluations contaminate later ones (406 of 441 grid points differ, by up to 10 output units).
Correct use needs a new engine per evaluation, which would time model construction, so no FLS timings are published.
This rests on inspecting the 1.1.6 assembly and on the observed numbers; the repro is the `INFO FLS engine REUSED` line
of `compare-check`.

### Timings (one operation = one evaluation; Lotfi through the span overload with explicit workspace)

Mamdani, `Accord.Fuzzy` vs Lotfi (same scheme, and Lotfi Exact for the same model); baseline = Lotfi same scheme:

| Method                                  | Intervals | Mean        | Error       | StdDev      | Ratio | Allocated |
|---------------------------------------- |---------- |------------:|------------:|------------:|------:|----------:|
| Accord.Fuzzy (SetInput x2 + Evaluate)   | 100       |  3,044.6 ns |    44.34 ns |    34.62 ns |  6.33 |     586 B |
| Lotfi Riemann(N+1), same scheme         | 100       |    481.0 ns |     7.04 ns |     5.49 ns |  1.00 |         - |
| Lotfi Exact, same model                 | 100       |    220.1 ns |     5.13 ns |     4.01 ns |  0.46 |         - |
| Accord.Fuzzy (SetInput x2 + Evaluate)   | 1000      | 20,582.9 ns |   454.78 ns |   355.06 ns |  4.55 |     586 B |
| Lotfi Riemann(N+1), same scheme         | 1000      |  4,524.9 ns |    97.68 ns |    76.26 ns |  1.00 |         - |
| Lotfi Exact, same model                 | 1000      |    218.7 ns |     3.27 ns |     2.56 ns |  0.05 |         - |

Zero-order Sugeno, `Imagibee.Fuzzy` vs Lotfi (baseline = Lotfi):

| Method                                       | Mean     | Error    | StdDev   | Ratio | Allocated |
|--------------------------------------------- |---------:|---------:|---------:|------:|----------:|
| Imagibee.Fuzzy (zero-order Sugeno)           | 22.77 ns | 0.411 ns | 0.321 ns |  0.60 |      88 B |
| Lotfi Sugeno (min / max, weighted average)   | 37.81 ns | 3.034 ns | 2.007 ns |  1.00 |         - |

`Imagibee.Fuzzy` was faster than Lotfi on this model (22.8 vs 37.8 ns per evaluation); it allocates 88 B per
evaluation, Lotfi nothing. Its scope is much smaller: trapezoid memberships, a weighted average of constants, no
variables or rule language, and mutable shared state (not safe to share between threads as written).

### Packages and warnings

- The comparison packages are restored only with `LotfiComparison=true`; the default build references only
  BenchmarkDotNet and the Lotfi project.
- `FLS` targets .NET Framework 4.5 only, so its reference carries `NoWarn="NU1701"` (otherwise
  `TreatWarningsAsErrors` fails the restore). It is pure managed code and ran correctly on .NET 10 in `compare-check`.

## Caveats

- One machine, one day (2026-11-29), a reduced job; most rows show an `Error` below 5 % of the mean, a few up to
  about 8 % (Controller49 with Midpoint(100), the Lotfi Sugeno comparison row).

- The sampled schemes are the current implementation in `src/Lotfi/Engine/Sampling`; regenerate the timing and
  accuracy tables with the commands above if their numerics change.
- Comparison results apply only to the stated triangle/trapezoid model and these library versions.
