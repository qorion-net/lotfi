# Lotfi

Exact fuzzy logic for .NET, Unity and Unreal Engine.

Lotfi is a fuzzy inference library (Mamdani, Sugeno, Tsukamoto) with no dependencies. MATLAB's Fuzzy Logic Toolbox,
FuzzyLite and scikit-fuzzy defuzzify by sampling the output set on a grid; Lotfi integrates it **analytically**
(centroid, bisector and maxima), so the result has no discretisation error and there is no resolution to tune.

Targets `net10.0`, `net8.0` and `netstandard2.1` (Unity).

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

## Features

- **Exact defuzzification** for piecewise-linear output terms (triangles, trapezoids, ramps, rectangles, discrete
  points). Smooth terms such as Gaussians are approximated by an adaptive interpolant, to within 3.8·10⁻⁶ of the
  term's height. Sampling schemes that reproduce FuzzyLite, scikit-fuzzy and MATLAB are available when identical
  numbers matter.
- **Inference**: Mamdani, Takagi–Sugeno (constant and linear), Tsukamoto.
- **Building blocks**: 18 membership functions, 7 T-norms, 9 S-norms, hedges; all extensible.
- **Rule language**: `and` / `or` / parentheses, hedges, weights, Unicode names; or a typed API without strings.
- **Defuzzifiers**: centroid, bisector, mean / smallest / largest of maxima, weighted average and sum.
- **Files**: reads and writes FuzzyLite `.fll` and MATLAB `.fis`.
- **Runtime**: immutable, thread-safe systems; an allocation-free span API.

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

Reference values produced by running pyfuzzylite 8.0.6, scikit-fuzzy 0.5.0, MATLAB R2026b Update 1 with Fuzzy Logic
Toolbox 26.2, and GNU Octave's fuzzy-logic-toolkit 0.6.2 are reproduced by Lotfi's matching sampling scheme; the
largest difference is 7.5e-13. The MATLAB suites include `.fis` files written by MATLAB and files written by Lotfi.
22 documented deviations are excluded and counted in the
[conformance report](https://github.com/qorion-net/lotfi/blob/main/conformance/REPORT.md).

## More

- [Documentation](https://github.com/qorion-net/lotfi) and [benchmarks](https://github.com/qorion-net/lotfi/blob/main/benchmarks/README.md).
- A Unity package and an Unreal Engine plugin live in the same repository.

MIT licensed. Named after Lotfi A. Zadeh, who introduced fuzzy sets in 1965.

Lotfi is an independent project, not affiliated with or endorsed by the owners of the tools it works with. MATLAB is
a registered trademark of The MathWorks, Inc.; Unity is a trademark of Unity Technologies; Unreal Engine is a
trademark of Epic Games, Inc.; FuzzyLite is a trademark of FuzzyLite Limited.
