<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo-wordmark-dark.svg">
    <img alt="Lotfi" src="assets/logo-wordmark-light.svg" height="56">
  </picture>
</p>

<p align="center">Exact fuzzy logic for .NET, Unity and Unreal Engine.</p>

<p align="center">
  <a href="https://github.com/qorion-net/lotfi/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/qorion-net/lotfi/actions/workflows/ci.yml/badge.svg"></a>
  <a href="https://www.nuget.org/packages/Lotfi"><img alt="NuGet" src="https://img.shields.io/nuget/v/Lotfi.svg"></a>
  <a href="LICENSE"><img alt="License: MIT" src="https://img.shields.io/github/license/qorion-net/lotfi.svg"></a>
</p>

<p align="center">English · <a href="README.pl.md">Polski</a></p>

Lotfi is a fuzzy inference library (Mamdani, Sugeno, Tsukamoto) with no dependencies. MATLAB's Fuzzy Logic Toolbox,
FuzzyLite and scikit-fuzzy defuzzify by sampling the output set on a grid; Lotfi integrates it **analytically**
(centroid, bisector and maxima), so the result has no discretisation error and there is no resolution to tune.

## Install

```sh
dotnet add package Lotfi
```

Targets `net10.0`, `net8.0` and `netstandard2.1` (Unity). The library is pure managed code and its C++ port uses only
the standard library. Nothing in it is platform-specific, so it is expected to run wherever .NET, Unity and Unreal
Engine do; [Verification](#verification) lists what has been tested.

## Usage

```csharp
using Lotfi;

var tipper = FuzzySystem.Mamdani()
    .Input("service", 0, 10, v => v
        .Gaussian("poor", center: 0, sigma: 1.5)
        .Gaussian("good", center: 5, sigma: 1.5)
        .Gaussian("excellent", center: 10, sigma: 1.5))
    .Input("food", 0, 10, v => v
        .Trapezoid("rancid", 0, 0, 1, 3)
        .Trapezoid("delicious", 7, 9, 10, 10))
    .Output("tip", 0, 30, v => v
        .Triangle("cheap", 0, 5, 10)
        .Triangle("average", 10, 15, 20)
        .Triangle("generous", 20, 25, 30))
    .Rules("""
        if service is poor or food is rancid then tip is cheap
        if service is good then tip is average
        if service is excellent or food is delicious then tip is generous
        """)
    .Build();

double tip = tipper.Evaluate(("service", 3.0), ("food", 8.0))["tip"];   // 18.0059
```

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/inference-dark.svg">
  <img alt="Three panels for service 3 and food 8. a: the inputs meet their terms at the degrees 0.135, 0.411 and 0.500. b: the three output terms clipped at those degrees. c: the aggregated set with its centroid at 18.006." src="docs/images/inference-light.svg">
</picture>

What that call computes: **a** the inputs are fuzzified, **b** each rule clips its output term, **c** the centroid of
the combined set is the tip.

## Exact defuzzification

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/exact-vs-sampled-dark.svg">
  <img alt="Two panels. a: the aggregated output set with its 10 exact breakpoints, 12 midpoint samples, and the two centroids, 18.006 (exact) and 17.850 (midpoint). b: maximum centroid error against the number of samples for midpoint, Riemann and trapezoidal sampling, falling from about 1 at 8 samples to about 5e-6 at 4096." src="docs/images/exact-vs-sampled-light.svg">
</picture>

**a** The output set above has 10 breakpoints. Lotfi integrates it in closed form (18.006); 12 midpoint samples give
17.850. **b** Sampling error shrinks with resolution but never reaches zero; the exact result has none.

- Exact for piecewise-linear output terms (triangles, trapezoids, ramps, rectangles, discrete points). Smooth terms
  such as Gaussians are approximated by an adaptive interpolant, to within 3.8·10⁻⁶ of the term's height.
- Also the fastest option measured: tens of breakpoints instead of hundreds of samples.
- Sampling schemes that reproduce FuzzyLite, scikit-fuzzy and MATLAB are available when identical numbers matter.

Details: [Defuzzification](docs/defuzzification.md).

## Features

| | |
|---|---|
| Inference | Mamdani, Takagi–Sugeno (constant and linear), Tsukamoto |
| Building blocks | [18 membership functions](docs/membership-functions.md), 7 T-norms, 9 S-norms, hedges; all extensible |
| Rule language | `and` / `or` / parentheses, hedges, weights, Unicode names; or a typed API without strings |
| Defuzzifiers | Centroid, bisector, mean / smallest / largest of maxima, weighted average and sum |
| Files | Reads and writes FuzzyLite `.fll` and MATLAB `.fis` |
| Runtime | Immutable, thread-safe systems; an allocation-free span API |
| Engines | Unity package and Unreal Engine plugin, each with a visual model editor |

```csharp
FuzzySystem.Load("model.fis").Save("model.fll");            // convert between formats

Span<double> outputs = stackalloc double[1];
tipper.Evaluate([3.0, 8.0], outputs);                       // no allocations

Console.WriteLine(tipper.Explain(("service", 3.0), ("food", 8.0)));   // every degree and rule activation
```

Mistakes in rules are reported with their position:

```text
Rule 2, column 15: unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?
    if service is excelent then tip is generous
                  ^^^^^^^^
```

## Verification

Reference values were produced by running each tool; Lotfi's matching sampling scheme reproduces them:

<!-- conformance-summary-readme:begin (source: conformance/REPORT.md) -->
| Reference tool | Values compared | Max difference |
|---|---:|---:|
| pyfuzzylite 8.0.6 (FuzzyLite) | 35,281 | 7.5e-13 |
| scikit-fuzzy 0.5.0 | 3,730 | 4.2e-13 |
| MATLAB R2026b Update 1, Fuzzy Logic Toolbox 26.2 | 19,904 | 6.8e-13 |
| Octave fuzzy-logic-toolkit 0.6.2 | 4,827 | 1.4e-14 |
<!-- conformance-summary-readme:end -->

- The 68 MATLAB suites include `.fis` files written by MATLAB's `writeFIS` and files written by Lotfi, which MATLAB's
  `readfis` reads without a warning. GNU Octave's toolkit is the reference anyone can run without a licence.
- The exact mode agrees with an independent brute-force integration (2,000,000 samples) on 18,859 values, within the
  brute-force method's error bound (largest difference 3.8e-8).
- 22 documented [deviations](conformance/deviations.json) (tool bugs and deliberate differences, 449 values) are
  excluded and counted in the [report](conformance/REPORT.md).
- 1,072 unit tests and 415 conformance tests run on .NET 10, .NET 8 and the `netstandard2.1` build. The C++ port
  replays the reference files it can read (81 of the 182 suites; it has no `.fis` reader) on GCC, Clang and MSVC.
- The .NET tests pass on Windows x64, Linux x64, Linux ARM64 and macOS ARM64; the C++ tests on Windows x64, Linux x64
  and Linux ARM64 (emulated).

## Performance

<!-- benchmarks-headline:begin (source: benchmarks/README.md) -->
| One evaluation | Time | Allocated |
|---|---:|---:|
| Mamdani, 2 inputs, 3 rules, exact centroid | 432 ns | 0 B |
| Mamdani, 2 inputs, 49 rules, exact centroid | 637 ns | 0 B |
| Sugeno, 2 inputs, 3 rules | 46 ns | 0 B |
<!-- benchmarks-headline:end -->

Ryzen 9 7900X, .NET 10. Method, full tables and a comparison with other .NET libraries:
[benchmarks](benchmarks/README.md).

## Unity and Unreal Engine

**Unity.** The package `net.qorion.lotfi` imports `.fll` / `.fis` files as assets, evaluates them with a `FuzzyBrain`
component, plots the model in its inspectors and edits it in the Model Editor. Mono and IL2CPP.
[Guide](unity/net.qorion.lotfi/README.md).

**Unreal Engine.** The plugin has a header-only C++17 port (standard library only) that reads the same `.fll` files
and returns the same numbers, and a Model Editor for the model assets.
[Guide](unreal/README.md).

Tested in Unity 6.3 LTS (Editor, Mono and IL2CPP players) and Unreal Engine 5.8.4 (Editor and a packaged Shipping
build) on Windows: every build reproduces the reference values, and the players match the editors bit for bit. These
are the supported engine versions; older ones are not supported. Other platforms are expected to work, but have not
been run.

An imported file is evaluated the way its own tool would: a FuzzyLite `.fll` keeps FuzzyLite's sampling unless the file
or the import setting asks for exact integration. Models created in the Model Editors are exact.

## Documentation

[Getting started](docs/getting-started.md) ·
[Concepts](docs/concepts.md) ·
[Membership functions](docs/membership-functions.md) ·
[Rule language](docs/rule-language.md) ·
[Inference](docs/inference.md) ·
[Defuzzification](docs/defuzzification.md) ·
[File formats](docs/file-formats.md) ·
[Performance](docs/performance.md) ·
[Diagnostics](docs/diagnostics.md) ·
[Conformance](docs/conformance.md) ·
[Architecture](docs/architecture.md) ·
[Contributing](CONTRIBUTING.md)

## License

[MIT](LICENSE). Named after Lotfi A. Zadeh, who introduced fuzzy sets in 1965.

Lotfi is an independent project, not affiliated with or endorsed by the owners of the tools it works with. MATLAB is
a registered trademark of The MathWorks, Inc.; Unity is a trademark of Unity Technologies; Unreal Engine is a
trademark of Epic Games, Inc.; FuzzyLite is a trademark of FuzzyLite Limited.
