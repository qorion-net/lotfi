# Lotfi — engineering specification

> The behavioural contract of the library and its ports. Named after Lotfi A. Zadeh, who introduced fuzzy sets in 1965.
> Tagline: **Exact fuzzy logic for modern .NET, Unity and Unreal.**

Lotfi is a zero-dependency fuzzy inference library. The reference implementation is C# (`src/Lotfi`). A header-only
C++17 runtime (`unreal/Lotfi/...`) evaluates the same `.fll` models for Unreal Engine and is verified against the C#
implementation with shared golden vectors.

Differentiators, in priority order:

1. **Exact defuzzification.** For piecewise-linear output sets the aggregated set is itself piecewise-linear, so
   centroid / bisector / maxima are computed analytically — no sampling, no resolution knob.
2. **Proven numerical conformance** against scikit-fuzzy, FuzzyLite (pyfuzzylite), MATLAB's Fuzzy Logic Toolbox and
   Octave's MATLAB-compatible fuzzy-logic-toolkit, via committed golden files and reproducible generator scripts.
3. **Import/export of `.fis` (MATLAB) and `.fll` (FuzzyLite).**
4. **Immutable compiled engine**: thread-safe, allocation-free hot path, works under Unity IL2CPP.
5. **Game-engine integrations**: Unity UPM package, Unreal plugin.

---

## 1. Repository layout

```
/                          repo root
  Lotfi.slnx
  global.json  Directory.Build.props  Directory.Packages.props  .editorconfig
  src/Lotfi/                         core library  (net10.0; net8.0; netstandard2.1)
  tests/Lotfi.Tests/                 unit tests (xUnit v3)
  tests/Lotfi.Conformance.Tests/     golden tests driven by /conformance/golden/*.json
  benchmarks/Lotfi.Benchmarks/       BenchmarkDotNet
  samples/Tipper/                    console quick start
  samples/NpcBrain/                  headless NPC simulation (the Unity sample's brain, as a console program)
  tools/Lotfi.DocGen/                renders SVG plots for docs
  conformance/                       reference generators (Python via uv, Octave, MATLAB) + models + golden JSON
  unity/net.qorion.lotfi/             Unity package (UPM)
  unreal/Lotfi/                      Unreal Engine plugin; C++ core lives in Source/Lotfi/Public/lotfi/
  cpp/                               standalone CMake project + tests for the C++ core
  docs/                              user documentation (markdown)
  .github/                           workflows, templates
```

Build rules (all .NET projects):

- SDK 10 (`global.json`, `rollForward: latestFeature`), `LangVersion=latest`, `Nullable=enable`,
  `TreatWarningsAsErrors=true`, `AnalysisLevel=latest-recommended`, `GenerateDocumentationFile=true` for `src/`,
  deterministic, `ContinuousIntegrationBuild` on CI, SourceLink, symbol packages (`snupkg`).
- Central package management (`Directory.Packages.props`). The core library has **zero** package references that flow
  to consumers (build-time-only analyzers with `PrivateAssets=all` are fine).
- `netstandard2.1` must compile with internal polyfills for the language features the code uses (today
  `IsExternalInit` and `CallerArgumentExpressionAttribute`; add `RequiredMemberAttribute` & co. only if `required` is
  used — no dead polyfills) kept in `src/Lotfi/Polyfills/` under `#if NETSTANDARD2_1`.
- Tests: xUnit v3 on the 3.x line with the VSTest adapter (xunit.v3 4.x needs Microsoft.Testing.Platform v2, which
  drops the VSTest mode of `dotnet test` on SDK 10). `dotnet test -p:LotfiTestNetStandard=true` runs
  `tests/Lotfi.Tests` against the **netstandard2.1** build (the assembly Unity consumes).
- **IL2CPP/AOT safety**: no `System.Reflection.Emit`, no `dynamic`, no runtime code generation, no reflection in the
  evaluation path, no generic virtual methods over value types, no default interface methods. `IsAotCompatible=true`
  and `IsTrimmable=true` for net8.0+.
- Builds use a private artifacts directory: `dotnet build --artifacts-path <dir>` (same for `dotnet test`/`run`/
  `pack`), so several builds of one checkout never collide. Never create `bin/` or `obj/` inside the repo.
- Version: `0.1.0` (set once in `Directory.Build.props`). License: MIT. Authors: `Qorion`.
  Repository: `https://github.com/qorion-net/lotfi`.
- All identifiers, XML docs, exception messages and docs are in English. Culture-invariant number
  parsing/formatting everywhere (`CultureInfo.InvariantCulture`) — the maintainer's machine uses a comma decimal
  separator, so any culture bug shows up immediately; add a test that runs under `pl-PL`.

---

## 2. Public API (namespace `Lotfi`)

The API below is the contract. Names may gain overloads, but existing shapes must not drift without updating this file.

### 2.1 Quick start

```csharp
using Lotfi;

var system = FuzzySystem.Mamdani()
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

double tip = system.Evaluate(("service", 3.0), ("food", 8.0))["tip"];
```

### 2.2 Types

```csharp
public enum SystemKind { Mamdani, Sugeno, Tsukamoto }

public sealed class FuzzySystem                    // immutable, thread-safe, "compiled"
{
    public static FuzzySystemBuilder Mamdani();    // defaults: and=Minimum, or=Maximum, implication=Minimum,
                                                   //           aggregation=Maximum, defuzzifier=Centroid(Integration.Auto)
    public static FuzzySystemBuilder Sugeno();     // defaults: and=AlgebraicProduct, or=AlgebraicSum, defuzzifier=WeightedAverage
    public static FuzzySystemBuilder Tsukamoto();  // defaults: and=Minimum, or=Maximum, defuzzifier=WeightedAverage

    public string Name { get; }
    public SystemKind Kind { get; }
    public VariableCollection<InputVariable> Inputs { get; }    // IReadOnlyList<T> + this[string name] + TryGet + IndexOf
    public VariableCollection<OutputVariable> Outputs { get; }
    public IReadOnlyList<Rule> Rules { get; }
    public TNorm Conjunction { get; }
    public SNorm Disjunction { get; }
    public TNorm Implication { get; }              // Mamdani only (Sugeno/Tsukamoto: informational)

    // Convenience (allocates one small result object)
    public FuzzyResult Evaluate(params (string Name, double Value)[] inputs);
    public FuzzyResult Evaluate(IReadOnlyDictionary<string, double> inputs);
    public FuzzyResult Evaluate(ReadOnlySpan<double> inputs);              // positional, declared input order
    public FuzzyResult Evaluate(params double[] inputs);                   // positional: system.Evaluate(3.0, 8.0)

    // Hot path: zero allocations at steady state, thread-safe
    public void Evaluate(ReadOnlySpan<double> inputs, Span<double> outputs);
    public void Evaluate(ReadOnlySpan<double> inputs, Span<double> outputs, FuzzyWorkspace workspace);
    public FuzzyWorkspace CreateWorkspace();        // per-thread scratch buffers; not thread-safe itself

    // Diagnostics
    public Explanation Explain(params (string Name, double Value)[] inputs);
    public Explanation Explain(ReadOnlySpan<double> inputs);

    public FuzzySystemBuilder ToBuilder();          // copy for tuning / editing

    // IO shortcuts: FromFll/FromFis/Load/ToFll/ToFis/Save (section 3).
}

public sealed class FuzzySystemBuilder
{
    public FuzzySystemBuilder Named(string name);
    public FuzzySystemBuilder Input(string name, double min, double max, Action<InputVariableBuilder> configure);
    public FuzzySystemBuilder Output(string name, double min, double max, Action<OutputVariableBuilder> configure);
    public FuzzySystemBuilder And(TNorm conjunction);
    public FuzzySystemBuilder Or(SNorm disjunction);
    public FuzzySystemBuilder Implication(TNorm implication);
    public FuzzySystemBuilder Aggregation(SNorm aggregation);      // system default; outputs may override
    public FuzzySystemBuilder Defuzzifier(Defuzzifier defuzzifier); // system default; outputs may override
    public FuzzySystemBuilder Hedge(Hedge hedge);                   // register a custom hedge
    public FuzzySystemBuilder Rule(string text);                    // exactly one rule
    public FuzzySystemBuilder Rules(string text);                   // one rule per line; blank lines, `#` and `//` comments ignored
    public FuzzySystemBuilder Rule(RuleBuilder rule);               // typed API, see 2.6
    public FuzzySystemBuilder ClearRules();
    public FuzzySystem Build();                                     // validates everything, throws FuzzyDefinitionException
}
```

`InputVariableBuilder` / `OutputVariableBuilder` share term methods through a common generic base
(`VariableBuilder<TSelf>`), each returning `TSelf` for chaining:

```csharp
Term(string name, MembershipFunction function)
Triangle(name, a, b, c)                 Trapezoid(name, a, b, c, d)
Gaussian(name, center, sigma)           GaussianProduct(name, center1, sigma1, center2, sigma2)   // MATLAB gauss2mf
Bell(name, center, width, slope)        Sigmoid(name, inflection, slope)
SigmoidDifference(name, left, rising, falling, right)      SigmoidProduct(name, left, rising, falling, right)
ZShape(name, start, end)                SShape(name, start, end)
PiShape(name, bottomLeft, topLeft, topRight, bottomRight)
Ramp(name, start, end)                  Rectangle(name, start, end)
Cosine(name, center, width)             Concave(name, inflection, end)      Spike(name, center, width)
Binary(name, start, direction)          Discrete(name, params (double X, double Y)[] points)
Custom(name, Func<double, double> function)
```

Parameter order and semantics follow **FuzzyLite 6** term definitions exactly (they are the `.fll` interchange
format). `InputVariableBuilder` adds `OutOfRange(OutOfRangePolicy policy)` (`Clamp` *(default)*, `Allow`, `Throw`).
`OutputVariableBuilder` adds `Default(double value)` (returned when no rule fires; default = range midpoint, like
MATLAB), `ClampToRange(bool)` (default false), `Aggregation(SNorm)`, `Defuzzifier(Defuzzifier)`, and for
Sugeno systems `Constant(name, value)` and `Linear(name, ReadOnlySpan<double> coefficients, double constant)`
(coefficients in declared input order).

All term functions accept an optional `height` (default 1.0) where FuzzyLite does.

```csharp
public abstract class Variable { string Name; double Min; double Max; TermCollection Terms; int Index; }
public sealed class InputVariable : Variable  { OutOfRangePolicy OutOfRange; double[]/* or method */ Fuzzify(double x) ... }
public sealed class OutputVariable : Variable { double DefaultValue; bool ClampToRange; SNorm Aggregation; Defuzzifier Defuzzifier; }
public sealed class Term { string Name; MembershipFunction Function; int Index; double Membership(double x); }

public abstract class MembershipFunction
{
    public abstract double Evaluate(double x);                       // NaN in -> NaN out
    public virtual bool IsPiecewiseLinear { get; }                   // true => ToPiecewiseLinear is exact
    public virtual PiecewiseLinear ToPiecewiseLinear(double min, double max, int resolution); // exact or sampled approximation
    public virtual bool IsMonotonic { get; }                         // Tsukamoto
    public virtual double Inverse(double degree, double min, double max);  // Tsukamoto; NotSupportedException if !IsMonotonic
    public abstract string TypeName { get; }                         // "Triangle", "Gaussian", ... (FuzzyLite class name)
    public abstract IReadOnlyList<double> Parameters { get; }        // FuzzyLite parameter order, incl. height when != 1
    // static factories: MembershipFunction.Triangle(a, b, c), ...
}
// Concrete sealed classes in namespace Lotfi.Membership: Triangle, Trapezoid, Gaussian, GaussianProduct, Bell,
// Sigmoid, SigmoidDifference, SigmoidProduct, ZShape, SShape, PiShape, Ramp, Rectangle, Cosine, Concave, Spike,
// Binary, Discrete, Constant, Linear, Custom.
```

Membership-function details (implemented; binding for the C++ port):

- Formulas and comparisons follow pyfuzzylite 8 term definitions with **exact** comparisons (no `1e-6` fuzzy
  equality). Each concrete class exposes its parameters as named properties (`Triangle.Left/Top/Right/Height`, …).
- Parameters are validated by the constructors (`ArgumentException`; builders rethrow as `FuzzyDefinitionException`
  naming variable and term): no NaN; heights finite and ≥ 0; infinities only where FuzzyLite uses them —
  `Triangle` a = −∞ / c = +∞, `Trapezoid` outer shoulders (b = −∞ needs a = −∞, c = +∞ needs d = +∞, not both),
  `Binary` direction. Ordering: Triangle a ≤ b ≤ c, Trapezoid a ≤ b ≤ c ≤ d, SShape/ZShape start ≤ end, PiShape
  a ≤ b and c ≤ d; Ramp start ≠ end; Gaussian/GaussianProduct σ > 0, Cosine width > 0, Bell/Spike width ≠ 0;
  Discrete ≥ 1 point, x non-decreasing, y ≥ 0. `Rectangle` accepts its ends in either order (FuzzyLite).
- At a jump the value is the **largest** y there (closed shapes): `Triangle(0, 0, 5)(0) = 1`, `Rectangle(2, 4)(4) = h`,
  a repeated x in `Discrete` takes the larger y.
- `IsPiecewiseLinear`: Triangle, Trapezoid, Rectangle, Ramp, Binary, Discrete. Smooth terms' `ToPiecewiseLinear`
  samples `resolution` uniform segments plus the shape's characteristic points (listed in §2.4 under
  `Integration.Auto`). When a user-defined function claims `IsPiecewiseLinear` but returns breakpoints outside
  `[min, max]`, `Build()` restricts the set to the variable range (zero outside), so outputs cannot leave the range.
- `Parameters` (like every collection the public model exposes: `Rules`, `Names`, `Consequents`, `Hedges`,
  `Coefficients`, `Points`, the `Explanation` lists) is a read-only view built once; it cannot be cast back to a
  mutable array or list.
- `IsMonotonic` (Tsukamoto): Ramp, Sigmoid (slope ≠ 0), SShape/ZShape (start < end), Concave (inflection ≠ end), each
  with height > 0. `Inverse` limits the degree to `[0, height]` and the result to `[min, max]` (so asymptotic shapes
  map degree 0/height to a range end).
- `Constant`/`Linear` are Sugeno consequents only (rejected in inputs and in Mamdani/Tsukamoto outputs).
  `Linear.Evaluate(ReadOnlySpan<double> inputs)` computes `Σ cᵢxᵢ + k` (`Coefficients`, `Intercept`);
  `Linear.Evaluate(double)` throws `NotSupportedException`.

Additions to the shapes above (all implemented): `FuzzySystem.Aggregation` / `.Defuzzifier` (system defaults; the
effective values live on each `OutputVariable`); `FuzzySystemBuilder.Kind`, `Input(name, configure)` /
`Output(name, configure)` to edit an existing variable (e.g. after `ToBuilder()`), `VariableBuilder.Range(min, max)`,
`RemoveTerm(name)`, `Discrete(name, IEnumerable<(double X, double Y)> points, double height)`;
`VariableCollection<T>`/`TermCollection` derive from `NamedCollection<T>` (`Names`, `Contains`; an unknown name throws
`ArgumentException` with a suggestion); `InputVariable.Fuzzify(double x, Span<double> degrees)`. A builder can be
inspected (read-only views, e.g. of a `ToBuilder()` result): `FuzzySystemBuilder.Name`, `Kind`, `Conjunction`,
`Disjunction`, `ImplicationNorm`, `AggregationNorm`, `DefaultDefuzzifier`, `Inputs`/`Outputs` (the variable builders),
`RuleTexts` (rule-language text as written, canonical text for typed rules) and `VariableBuilder.Terms`
(`(Name, Function)` pairs).

### 2.3 Operators (namespace `Lotfi`)

```csharp
public abstract class TNorm { public abstract double Compute(double a, double b); public string Name { get; }
    public static TNorm Minimum, AlgebraicProduct, BoundedDifference, DrasticProduct, EinsteinProduct,
                        HamacherProduct, NilpotentMinimum { get; }  }
public abstract class SNorm { public abstract double Compute(double a, double b); public string Name { get; }
    public static SNorm Maximum, AlgebraicSum, BoundedSum, DrasticSum, EinsteinSum, HamacherSum,
                        NilpotentMaximum, NormalizedSum, UnboundedSum { get; }  }
public abstract class Hedge { public string Name { get; } public abstract double Apply(double degree);
    public static Hedge Not, Very, Somewhat, Extremely, Seldom { get; }
    public static Hedge Create(string name, Func<double, double> function); }
```

Definitions follow FuzzyLite 6 (`fl::Minimum`, …, `fl::Very`, …). Users can subclass `TNorm`/`SNorm` for custom
operators. Singletons are stateless and thread-safe. `Name` is the FuzzyLite class name (used by `.fll`); hedge names
are the lowercase FuzzyLite names (`not`, `very`, …). `TNorm.TryFromName`, `SNorm.TryFromName` and
`Hedge.TryFromName` map those names to the built-ins (for importers).

### 2.4 Defuzzification

```csharp
public abstract class Defuzzifier
{
    public static Defuzzifier Centroid(Integration? integration = null);          // null => Integration.Auto
    public static Defuzzifier Bisector(Integration? integration = null);
    public static Defuzzifier MeanOfMaxima(Integration? integration = null);
    public static Defuzzifier SmallestOfMaxima(Integration? integration = null);
    public static Defuzzifier LargestOfMaxima(Integration? integration = null);
    public static Defuzzifier WeightedAverage { get; }                            // Sugeno / Tsukamoto
    public static Defuzzifier WeightedSum { get; }
}

public sealed class Integration   // how the aggregated output set is represented
{
    public static Integration Auto { get; }             // exact when possible, otherwise adaptive PWL approximation
    public static Integration Exact { get; }            // Build() throws if the system is not exactly integrable
    public static Integration Midpoint(int resolution); // FuzzyLite-compatible: x_i = min + (i + 0.5)·dx, i = 0..n-1
    public static Integration Riemann(int samples);     // MATLAB-compatible: n points incl. both ends, Σxμ/Σμ
    public static Integration Trapezoid(int samples);   // scikit-fuzzy-compatible: polygon through n points incl. both ends
    public const int MinResolution = 2, MaxResolution = 1_000_000;   // the sampled schemes accept 2 ≤ n ≤ 1 000 000
    public IntegrationKind Kind { get; }  public int Resolution { get; }
}
```

`Defuzzifier` also exposes `Kind` (`DefuzzifierKind`), `Name` (FuzzyLite class name: `MeanOfMaximum`, …),
`Integration` (`null` for weighted) and `IsWeighted`; `Defuzzifier` and `Integration` have value equality.
`Integration.Auto.Resolution` is 1024 (the resolution of its `Midpoint` fallback; its interpolants are adaptive),
`Integration.Exact.Resolution` is 0. The sampled factories throw `ArgumentOutOfRangeException` outside
`[2, 1 000 000]` (the samples are tabulated at `Build()`, so the limit keeps a tiny file from forcing a huge table);
the readers report such a resolution (`defuzzifier: Centroid n`, `# lotfi: integration …`) as `FuzzyFormatException`
with its line.

**Exact pipeline (the heart of the library).** `PiecewiseLinear` is an immutable function made of linear segments
`(x0, y0) → (x1, y1)` with non-decreasing x and finite y ≥ 0; jump discontinuities are allowed (two segments meeting
at the same x with different y; e.g. `Rectangle`, or `Triangle(0, 0, 5)`). The value at a jump is the largest y at
that x, and the function is **zero outside** `[X[0], X[^1]]` (operands of `Max`/`Add` may have different domains).
API: `new PiecewiseLinear(ReadOnlySpan<double> x, ReadOnlySpan<double> y)`, `FromPoints(params (X, Y)[])`, `Count`,
`X`, `Y`, indexer, `Evaluate(x)`; `Area()`, `Centroid()`, … are methods (NaN when undefined: zero area, for the
maxima too). Operations, all exact up to floating point:

- `ClipAt(α)` → `min(α, f)`; `Scale(α)` → `α·f`; `BoundedDifference(α)` → `max(0, f + α − 1)`.
- `Max(f, g)` (upper envelope, inserts intersection points), `Add(f, g)`, `BoundedSum(f, g)` → `min(1, f + g)`.
- `Area`, `Centroid`, `Bisector`, `MaximaMean / MaximaSmallest / MaximaLargest`.

Crossings (`Internal/Pwl.cs`, binding for the port): clip, scale and Łukasiewicz are one transform
`u = clamp(scale·y + offset, lower, upper)` per breakpoint. On a segment `[x0, x1]` whose unclamped `u` crosses a
finite bound strictly (`u0 < level < u1` or `u0 > level > u1`), the crossing is
**always** written as `(clamp(x0 + t·(x1 − x0), x0, x1), level)` with `t = (level − u0)/(u1 − u0)` and the clamp
done by comparison (`x < x0 → x0`, `x > x1 → x1`, else x unchanged), even when the
rounded x lands on a segment end (it is not dropped). So clipping at a tiny level (1e-17, or 1e-12 far from the
origin) stays a clip and never turns a segment into a slope. `Max` treats intersections the same way: on a strict
sign change of `f − g` over a segment the point `(clamp(x0 + t·(x1 − x0), x0, x1), max(f(t), g(t)))`,
`t = d0/(d0 − d1)`, is always written. Coincident points are deduplicated by the buffer (exact equality only).

Degrees above 1 (term heights > 1, `UnboundedSum` disjunction, custom norms, hedges of degrees > 1) follow FuzzyLite
exactly, as the sampled pipelines do: the aggregated set is `aggregation(…aggregation(aggregation(0, I₁), I₂)…)`
starting from the zero set, so `BoundedSum` clips the **first** implied set at 1 too (`min(1, 0 + I₁)`, folded into
that set's transform as an upper bound); and `BoundedDifference` with `α > 1` gives `μ + α − 1 > 0` where `μ = 0`, so
it is applied to the term set on the whole output range (the exact pipeline otherwise trims zero tails before
implying). Every exactly integrable operator pair is checked against brute force with heights up to 2.

Segment formulas: area `= (x1−x0)(y0+y1)/2`; first moment `= (x1−x0)·(x0(2y0+y1) + x1(y0+2y1))/6` (taken about the
middle of the support). Centroid and bisector are scale-invariant, so tiny sets are rescaled: after the normal pass,
if `!(area ≥ 2⁻⁵⁰⁰ · (x_last − x_first))` (one multiply and compare; `area ≤ peak · span` guarantees every tiny set
gets here), compute `peak` = the largest y at the ends of the positive-width segments; if `0 < peak < 2⁻⁵⁰⁰`, the
result is recomputed with every y replaced by the exact `y·2^(−ilogb(peak))` (ldexp/scalbn; ilogb is exact for
subnormals), so denormal activations neither lose precision nor underflow the area to zero (which would wrongly
return the default). Otherwise the result of the normal pass stands, bit for bit as before.
Bisector: accumulate segment areas, then solve the quadratic inside the segment where the running area crosses half
the total. If the half-area point falls on a zero-density interval, return its midpoint. A running area within
`1e-12` of the total of half at the end of a segment counts as half there (the sweeps from both ends stop on that
boundary), so two lobes whose areas differ by rounding are a tie on every platform.

Maxima are taken over the **essential supremum**: only positive-width segments count. `M` = the largest one-sided
limit (`y` at either end) of a positive-width segment; with relative tolerance `1e-12` (`y ≥ M − 1e-12·M`) the maxima
are the positive-width segments with both ends at the maximum (intervals) and the ends of positive-width segments at
the maximum (isolated points: the apex of a triangle, the top of a ramp, a one-sided limit at a jump). Zero-width
steps and point values above the adjacent limits (e.g. the value 2 at x = 2 of `Rectangle(0, 2) + Rectangle(2, 10)`,
or a `Triangle(2, 2, 2)` spike) are ignored. Mean of maxima = length-weighted mean when any interval has positive
length, otherwise the mean of the distinct isolated points; smallest/largest = the first/last such end in x order.
A set without area (`M = 0`) gives NaN, so the output default applies, for every defuzzifier. The maxima defuzzifiers
are inherently discontinuous in the activations: two plateaus within the tolerance count as one maximum (their
length-weighted mean), while lowering one of them by more than `1e-12` relative moves the result to the other one
(e.g. `MeanOfMaxima` jumps from 5 to 9 when one of two equal rectangles is clipped at `1 − 1e-9`). This is expected
behaviour, not a defect.

Exactly integrable ⇔ every output term used by a rule `IsPiecewiseLinear` **and** implication ∈ {Minimum,
AlgebraicProduct, BoundedDifference} **and** aggregation ∈ {Maximum, BoundedSum, UnboundedSum} (the built-in
singletons; custom operator subclasses are never exact). The decision is per output, since aggregation and
defuzzifier are per output.

Before implying, the compiler restricts any term set reaching beyond `[min, max]` (only possible for a user function
that claims `IsPiecewiseLinear`) to the range: the value (and right limit) at `min`, the breakpoints strictly inside,
the left limit and value at `max`, zero outside. Built-in sets already span exactly `[min, max]`.

`Integration.Auto`: uses the exact pipeline when exactly integrable (operators); every output term that is not
piecewise-linear is then replaced at `Build()` by a **deterministic adaptive interpolant**, and operators without an
exact form fall back to `Midpoint(1024)` sampling. With PWL interpolants the clip/intersection points are still
computed exactly, so the error is only the interpolation error of smooth curves. The interpolant
(`Internal/AdaptiveInterpolation.cs`) must be reproduced bit for bit by a port: plain IEEE double arithmetic in the
order written, no fused multiply-add, no parallelism; given bit-identical membership values (the libm `exp`, `pow`,
`cos` of a platform may differ in the last bit, which can flip a refinement decision) the breakpoints are identical.

1. **Seeds.** `span = max − min`; `x_i = min + ((span · i) / 64)` for `i = 0..63` (`i` converted to double; multiply,
   then divide, then add), then `max` itself; plus every characteristic point `c` of the function with
   `min < c < max` (points that are NaN or ±∞ fail that test). Every seed equal to 0 becomes +0 (−0 → +0). Sort
   ascending and drop exact duplicates.
2. **Values.** `y = f(x)` for every seed in ascending order; a value that is NaN, ±∞ or negative is an error naming
   `x` (`FuzzyDefinitionException` from `Build()`). `H` = the largest seed value; `tolerance = 2⁻¹⁸ · H`
   (≈ 3.8·10⁻⁶·H); `minWidth = span · 2⁻⁴⁰`. Every seed segment starts *open*.
3. **Passes.** For each open segment `[a, b]` (values `fa`, `fb`), left to right: `w = b − a`; if `!(w > minWidth)` it
   closes. Otherwise `q1 = a + 0.25·w`, `m = a + 0.5·w`, `q3 = a + 0.75·w`; unless `a < q1 < m < q3 < b` (all strict)
   it closes. Otherwise evaluate `f(q1)`, `f(m)`, `f(q3)` (validated as in 2), `r = fb − fa`, and
   `e = max(|f(q1) − (fa + 0.25·r)|, max(|f(m) − (fa + 0.5·r)|, |f(q3) − (fa + 0.75·r)|))`; if `e ≤ tolerance` it
   closes, otherwise it is marked to split at `(m, f(m))`. After the sweep: if nothing is marked, stop; if
   `segments + marked > 4096`, stop without applying this pass; otherwise insert every marked midpoint (both halves
   open) and run the next pass.
4. The breakpoints `(x, f(x))` form the term's set on `[min, max]` (zero outside).

Characteristic points per class (formulas evaluated literally): Gaussian `c − σ, c, c + σ`; GaussianProduct
`c1 − σ1, c1, c2, c2 + σ2`; Bell `c − |w|, c, c + |w|`; Sigmoid `i` and, for `s ≠ 0`, `i − 2/|s|`, `i + 2/|s|`
(`2.0 / |s|` computed once); SigmoidDifference and SigmoidProduct the same for (left, rising) then (right, falling);
ZShape/SShape `start, 0.5·(start + end), end`; PiShape `a, 0.5·(a + b), b, c, 0.5·(c + d), d`; Cosine
`c − 0.5·w, c − 0.25·w, c, c + 0.25·w, c + 0.5·w`; Concave `inflection, end`; Spike `c − |w|/10, c, c + |w|/10`;
`Custom` and user-defined functions: none (uniform seeds only).

Achieved accuracy (measured): the maximum error stays ≤ 1.1·tolerance for every built-in smooth shape at any width
and offset (narrow Gaussians σ = 2·10⁻⁴ of the range, steep sigmoids, bells with slope 20, ranges near 10⁶ and
−3·10⁶), with 300–1400 segments per term (the former fixed 1024 uniform segments missed narrow terms: Gaussians
σ = 0.02 and 0.2 on [0, 100] gave 71.295 instead of 74.545; now 74.5454570). The tolerance is only checked at the probe
points: a feature of a custom function narrower than the probe spacing can be missed, and a jump is only narrowed down
to `minWidth`.

**Sampled pipelines** (`Midpoint`, `Riemann`, `Trapezoid`) exist for bit-level compatibility with other tools: term
memberships are pre-tabulated on the grid at `Build()`; evaluation applies implication and aggregation sample-wise
(`implication.Compute(activation, μ)`, `aggregation.Compute(accumulated, implied)`, accumulation starting at 0 — the
pyfuzzylite argument order) and then the scheme's quadrature. Each scheme's defuzzifier logic lives in its own small
class (`src/Lotfi/Engine/Sampling/*Scheme.cs`) whose XML comment names the tool version it matches; the conformance
suites verify them (`conformance/REPORT.md`). Implemented rules:

- **Midpoint** (pyfuzzylite 8.0.6): grid `min + (i + 0.5)·((max − min)/n)`; centroid `Σxμ/Σμ`; bisector = mean x of all
  samples whose `|cumulative/total − 0.5|` is minimal (sequential cumulative sum, exact ties); maxima = samples with
  `μ > 0` and `μ` equal to the largest sample.
- **Riemann** (MATLAB R2026b Update 1, Fuzzy Logic Toolbox 26.2 `evalfis`): grid `x_i = min + (i·(max − min))/(n − 1)`,
  `i = 0…n−1`, multiplied before dividing, last point not forced to `max`, no special form for symmetric ranges;
  centroid `Σxμ/Σμ`; bisector = the first sample at which the running sum of `μ` reaches `Σμ/2` (`≥`); maxima =
  samples equal to the largest sample: mean of their x, and for smallest/largest the one with the smallest/largest
  `|x|`, the first in x order among equal `|x|` (MATLAB's definition; on ranges without negative values the
  smallest/largest x). GNU Octave's fuzzy-logic-toolkit 0.6.2 (Octave 11.3) builds its grid symmetrically from both
  ends and takes the smallest index `m ≥ 1` whose masked trapezoid area exceeds half (returning the index); on the
  `octave-*` suites both give the same values within tolerance.
- **Trapezoid** (scikit-fuzzy 0.5.0, `numpy.linspace`): grid `i·((max − min)/(n − 1)) + min`, last point `max`;
  centroid = centre of area of the polygon through the samples; bisector = solved inside the first segment whose
  accumulated area (skfuzzy's per-segment formulas) reaches half the total (`≥`), with the true area before that segment
  (skfuzzy 0.5.0 reads 0 there after a zero-area segment — a tool bug, see `conformance/deviations.json`); maxima =
  samples equal to the largest sample.
- All schemes: no positive sample ⇒ NaN ⇒ `DefaultValue` (the tools differ here: NaN, range statistics, or an
  exception).

Performance rule: when aggregation is `Maximum` and implication is `Minimum`, `AlgebraicProduct` or
`BoundedDifference`, rules that target the same output term are merged first by taking the max of their activations
(exact for all three, since each is monotonic in the activation).

### 2.5 Evaluation semantics

1. **Inputs.** Any NaN input ⇒ all outputs NaN (no exception); this is checked first, before any input policy, by
   `Evaluate` and `Explain` alike (`Explain` then reports every input as given, and every degree, activation and
   output as NaN). Otherwise apply `OutOfRangePolicy`.
2. **Fuzzify** only the (variable, term) pairs referenced by rules.
3. **Rule activation** = antecedent degree × rule weight. Antecedent: propositions `var is [hedges] term`, hedges
   applied right-to-left (`not very hot` = `not(very(hot))`), combined with `and` (conjunction T-norm) and `or`
   (disjunction S-norm); `and` binds tighter than `or`; parentheses allowed.
4. **Mamdani**: for each consequent `out is term`, implied set = implication(activation, term); the output's
   aggregated set = aggregation over all implied sets; crisp value = defuzzifier. Consequents of rules with
   activation ≤ 0 are skipped (no effect for any norm, by the boundary axioms). No rule fired, or zero total area
   (also for the maxima defuzzifiers) ⇒ `DefaultValue`.
5. **Sugeno**: `z_i` = constant or linear function of the (policy-adjusted) crisp inputs; `WeightedAverage` =
   Σ wᵢzᵢ / Σ wᵢ, `WeightedSum` = Σ wᵢzᵢ, summed over every **fired consequent** (FuzzyLite 6 / MATLAB). Note for
   conformance: pyfuzzylite 8 first merges consequents on the same term with the aggregation operator, and MATLAB
   R2026b also counts a fired rule that leaves the output out (`.fis` index 0) with zᵢ = 0. Σ wᵢ = 0 ⇒
   `DefaultValue`.
6. **Tsukamoto**: `z_i = term.Inverse(w_i, Min, Max)`; same weighted average. All output terms must be monotonic.
7. `ClampToRange` clamps the final output to `[Min, Max]`, including `DefaultValue` (FuzzyLite `lock-range`); NaN
   stays NaN.

Defaults not fixed above: Sugeno implication = AlgebraicProduct and aggregation = UnboundedSum, Tsukamoto
implication = Minimum and aggregation = Maximum (informational, MATLAB-style). Mamdani outputs must use an integral
defuzzifier and Sugeno/Tsukamoto outputs a weighted one (checked by `Build()`). An output that no rule targets always
returns its `DefaultValue`. The span overloads require `inputs.Length == Inputs.Count` and
`outputs.Length >= Outputs.Count`; `OutOfRangePolicy.Throw` raises `ArgumentOutOfRangeException` (param `inputs`).

`FuzzyResult` is a small readonly struct over a `double[]`: `this[string]`, `this[int]`, `Value` (single-output
systems), `Count`, `ToDictionary()`, enumerable as `(Name, Value)` pairs; also `Values` (span), `TryGetValue`, and
value equality (same system, same values).

`Explanation` (allocating, for tooling/inspectors): inputs with every term's membership degree; every rule with
antecedent degree, weight and activation; every output with crisp value, per-term activation and the aggregated set
as `PiecewiseLinear` (Mamdani); `ToString()` renders a readable multi-line report. Types: `InputExplanation`
(`Variable`, `RawValue`, `Value`, `Degrees`), `RuleExplanation` (`Rule`, `Number`, `AntecedentDegree`, `Weight`,
`Activation`), `OutputExplanation` (`Variable`, `Value`, `IsDefault`, `Activations`, `AggregatedSet`), and
`TermDegree(Term, Degree)`. A term's activation is the output's aggregation operator applied to the activations of
the rules concluding it; a sampled pipeline reports the polygon through its samples as the aggregated set.

Thread-safety: `FuzzySystem` is deeply immutable after `Build()`. The span overload without workspace rents an
internal workspace through a lock-free pool (`Engine/WorkspacePool.cs`): each system strongly owns a small array of
lazily created workspaces (`clamp(2·ProcessorCount, 4, 128)` slots), and each workspace has an in-use flag claimed by
compare-and-swap and cleared on return, so no workspace is ever used by two evaluations at once (re-entrant
evaluation, e.g. a `Custom` term that evaluates a system, simply claims another one). The only static mutable state
is one `[ThreadStatic]` **weak** hint per thread (a `WeakReference<FuzzyWorkspace>` allocated once and re-targeted) to
the workspace that thread used last: for one thread evaluating one system, claiming it touches no shared cache line;
otherwise the slot array is scanned from a thread-specific offset (`managedThreadId mod slots`), so alternating
between systems stays allocation-free. Being weak, the hint never keeps a dropped system or its buffers alive. When
every slot is busy, a temporary workspace serves that one evaluation.

### 2.6 Rule language

```
rule        := 'if' antecedent 'then' consequent ('and' consequent)* ('with' number)?
antecedent  := or_expr
or_expr     := and_expr ('or' and_expr)*
and_expr    := primary ('and' primary)*
primary     := '(' or_expr ')' | proposition
proposition := identifier 'is' hedge* identifier
consequent  := identifier 'is' identifier
identifier  := (letter | '_') (letter | digit | '_')*        // Unicode letters/digits: "obsługa", "wyśmienita" are valid
```

Keywords (`if then is and or with`) are case-insensitive; names are case-sensitive (ordinal). Keywords and hedge
names are reserved and cannot be used as variable/term names (definition-time error). Errors are
`RuleSyntaxException : FuzzyDefinitionException` with `Line`, `Column`, the offending rule text, and a
"did you mean …?" suggestion (Levenshtein) for unknown variables/terms/hedges, e.g.

```
Rule 2, column 15: unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?
    if service is excelent then tip is generous
                  ^^^^^^^^
```

Typed API (no strings to parse; identical semantics):

```csharp
using static Lotfi.RuleBuilder;   // or Rule.When(...)
builder.Rule(When(Is("service", "poor") | Is("food", "rancid")).Then("tip", "cheap").WithWeight(0.8));
// Antecedent supports &, |, and .Not() / .Very() / .Somewhat() / .With(Hedge) on propositions.
```

`Rule` (immutable): `Antecedent` (expression tree: `Proposition`, `AndExpression`, `OrExpression` — public, so tools
can inspect them), `Consequents`, `Weight`, `Text` (canonical text that round-trips through the parser).

Long and nested rules (binding for the port; no recursion proportional to the length of a rule anywhere):

- **Nesting cap.** Parentheses may be nested at most `Expression.MaxNesting = 64` levels deep. The parser counts open
  parentheses and throws `RuleSyntaxException` at the 65th `(` (`parentheses are nested more than 64 levels deep`,
  with line/column; `.fll` readers report it as `FuzzyFormatException` on the rule's line). Typed expressions enforce
  the same cap on the parentheses their canonical text needs: `nesting(p) = 0` for a proposition and
  `nesting(l op r) = max(nesting(l) + [prec(l) < prec(op)], nesting(r) + [prec(r) ≤ prec(op)])` with `or` < `and` <
  proposition; the `AndExpression`/`OrExpression` constructors (hence `&`, `|`) throw `FuzzyDefinitionException`
  above 64. So every `Rule.Text` parses back, and every walk that recurses only into nested groups is bounded.
- **Chains.** `a and b and c` is `and(and(a, b), c)` — the left fold, also for custom, non-associative norms. The
  public tree keeps the binary shape (`AndExpression(AndExpression(a, b), c)`, so its left spine is as long as the
  chain); every walker flattens the left spine of same-connective nodes iteratively into a chain of operands and
  only recurses into operands that are groups (an `or` inside an `and`, an `and` inside an `or`, or a parenthesised
  same-connective chain on the right), which is bounded by about `2·64 + 2` levels. The parser collects chains in
  loops into n-ary syntax nodes; rules compile to n-ary nodes evaluated by a left-fold loop
  (`acc = o₀; acc = T(acc, oᵢ)`); proposition enumeration uses an explicit stack. Chains of 100 000 propositions are
  parsed, resolved, compiled, evaluated, written and read (`.fll`, `.fis`) on a default stack.
- Error labels that render a rule (`Rule n ('…')`) are built only when an error is thrown.
- Weights: `−0` is stored as `+0` everywhere (`RuleBuilder.WithWeight`, the `Rule` constructor, so also `.fis` and
  typed rules), since `with -0` cannot be read back.
- `Rule(text)` with empty or comment-only text throws `RuleSyntaxException` (`the rule is empty …`, line 1 column 1
  of the given text).

Details (implemented): `Rule(text)`/`Rules(text)` parse eagerly, so syntax errors throw at that call; names are
resolved by `Build()` (variables, terms and hedges may be declared in any order). "Rule n" is the 1-based position of
the rule in the system; `Line`/`Column` are 1-based in the text passed to the builder. `Rule(text)` takes exactly one
rule, which may span lines; `#` and `//` start comments anywhere on a line. Keywords are also reserved
case-insensitively as names (`Then` is invalid). Suggestions use the edit distance with transpositions (threshold
`max(1, len/3)`). In the typed API `Proposition` carries `VariableName`, `TermName` and `Hedges` (reading order,
outermost first); `.Not()`, `.Very()`, `.With(h)` wrap the proposition, so `Is("t", "hot").Very().Not()` reads
`t is not very hot`. Custom `Hedge` objects used by typed rules are registered automatically (a different hedge under
the same name is an error). Errors in typed rules are `FuzzyDefinitionException`s naming the rule:
`Rule 3 ('if service is excelent then tip is generous'): unknown term 'excelent' for variable 'service'. Did you mean
'excellent'?`.

### 2.7 Exceptions

`FuzzyException` (base) → `FuzzyDefinitionException` (invalid model; thrown by builders/`Build()`),
`RuleSyntaxException`, `FuzzyFormatException` (file import; has `Line`), plus standard `ArgumentException` family for
bad call arguments (unknown input name, wrong span length). Messages always name the offending variable/term/rule.

`Build()` validation includes: duplicate/invalid names, `min < max`, valid MF parameters (no NaN; infinities only for
the FuzzyLite shoulders listed in §2.2; ordering, e.g. triangle `a ≤ b ≤ c`), at least one input/output/rule, every
rule reference resolves, weight in [0, 1], Sugeno outputs only use Constant/Linear terms with matching coefficient
count, Tsukamoto monotonicity, defuzzifier kind matches the system kind, operator / `Integration.Exact` compatibility.
Problems local to one call (name, range, term parameters, duplicate names, rule syntax) are reported by that builder
call; the others by `Build()`. `FuzzyFormatException` also has a `(message, line, innerException)` constructor for
importers.

---

## 3. File formats (namespace `Lotfi.IO`)

```csharp
public static class FllFormat { FuzzySystem Read(string text, FllReadOptions? o = null); string Write(FuzzySystem s, FllWriteOptions? o = null); }
public static class FisFormat { FuzzySystem Read(string text, FisReadOptions? o = null); string Write(FuzzySystem s, FisWriteOptions? o = null); }
// + FuzzySystem.FromFll / FromFis / Load(path) / ToFll() / ToFis() / Save(path) (format chosen by extension)
```

- **Fidelity by default**: an imported model reproduces the source tool's numbers. `.fll` `defuzzifier: Centroid 100`
  ⇒ `Integration.Midpoint(100)`; `.fis` ⇒ `Integration.Riemann(101)`; `.fll` `lock-range` ⇒ `Clamp`/`Allow`;
  `.fis` inputs ⇒ `Allow` (MATLAB's `evalfis` evaluates the terms at the given value); `.fll` `default: nan` ⇒ NaN
  default. Read options allow overriding the integration
  (`Integration = Integration.Auto` to get exact results from an imported model).
- `.fll`: FuzzyLite 6 syntax, tolerant of FuzzyLite 5 legacy keys (`accumulation`, T-norm in `activation`).
  Several rule blocks are merged when their operators are identical, otherwise `FuzzyFormatException`. Unsupported
  features (`activation` other than `General`, `lock-previous: true`, `Function` terms, hedges in consequents,
  `any`) raise `FuzzyFormatException` naming the line — never silently change semantics.
- `.fis`: MATLAB Fuzzy Logic Toolbox text format, `mamdani` and `sugeno`; all built-in MF types
  (`trimf trapmf gaussmf gauss2mf gbellmf sigmf dsigmf psigmf zmf smf pimf linzmf linsmf constant linear`), numeric
  rule lines with negation (negative index), don't-care (0), weights and connective. Names with characters outside
  the identifier grammar are sanitized (`' '`→`_`) with the original preserved on round-trip where possible. A type-2
  file (MATLAB writes `Type='mamdani'` with a `TypeReductionMethod` key and a lower function after each MF's
  parameters) is rejected with a message that says type-2.
- Export writes numbers with round-trippable invariant formatting: `"R"` when it parses back to the same bits (always
  on .NET Core 3.0+), otherwise `"G17"` (runtimes consuming netstandard2.1, such as Mono/IL2CPP, do not guarantee
  `"R"`). Read(Write(s)) must evaluate identically to `s`, with one documented exception: a `.fis` rule cannot store
  the order of its propositions (one term index per input), so they are read back in input order; a rule written in
  another order is then combined in another order, which for non-idempotent operators (e.g. AlgebraicProduct over
  three or more propositions) can differ in the last few ulp. Rules in input order round-trip bit-identically.
- `.fll` writing rejects (`FuzzyFormatException`) a system name the reader could not restore: one containing `#`
  (a comment) or a line break, or with leading or trailing whitespace (trimmed). Variable and term names are
  identifiers by construction and always safe.
- Declared counts (`NumInputs`, `NumOutputs`, `NumMFs`, `NumRules`) never size an allocation; sampled resolutions are
  limited to `[2, 1 000 000]` (§2.4).
- `FuzzySystem.Load`/`Save` let the file system's exceptions through and document them: `FileNotFoundException`,
  `DirectoryNotFoundException`, `PathTooLongException`, `IOException`, `UnauthorizedAccessException` (also for a
  path that is a directory), `NotSupportedException` (invalid path format on some runtimes), besides
  `ArgumentException`/`ArgumentNullException` and `FuzzyFormatException`.

---

## 4. Conformance

`conformance/models/*.fll|*.fis` hold the model definitions; `conformance/golden/<suite>.json` hold cases:

```json
{
  "suite": "skfuzzy-tipper",
  "reference": { "tool": "scikit-fuzzy", "version": "0.5.0", "generator": "generators/skfuzzy_gen.py" },
  "model": { "path": "models/tipper.fll", "format": "fll" },
  "integration": { "kind": "trapezoid", "resolution": 301 },
  "inputs": ["service", "food"],
  "outputs": ["tip"],
  "tolerance": 1e-9,
  "cases": [ { "in": [3.0, 8.0], "out": [17.123456789012345] } ]
}
```

Numbers are written with 17 significant digits. `null` in `out` means NaN / "no rule fired". The C# conformance
tests and the C++ tests both consume these files. A second family of golden files, `golden/lotfi-*.json`
(`"tool": "lotfi"`), is generated *by the C# reference implementation* (exact mode) to pin the C++ port.

Implemented (details in `conformance/README.md`): `tests/Lotfi.Conformance.Tests` replays every suite (one test per
suite) with the suite's integration passed through the read options (`compare: exact` suites with
`Integration.Exact`); Octave bisector suites are compared with their `outDerivedX`. The `matlab-*` suites
(`generators/matlab_gen.py`) include files written by MATLAB's `writeFIS` and files written by Lotfi's `.fis` writer
(`Harness/FisExports.cs`; a test checks that the committed files equal the writer's current output). Reference-tool behaviour that Lotfi
deliberately does not reproduce is listed, one suite and one case predicate per entry with a one-line justification, in
`conformance/deviations.json`; selected values are still evaluated and reported, never hidden behind a looser
tolerance. `lotfi-*` files carry `"integration": {"kind": "exact" | "auto" | "none"}` (applied to every integral
defuzzifier through the read options) and `"toleranceMode": "relative"`: `|actual − expected| ≤ tolerance · max(1, |expected|)`
with `tolerance` 1e-12. A model path is relative to `conformance/` and may leave it: `lotfi-unity-npc-brain` pins the
showcase brain single-sourced in the Unity package (`../unity/net.qorion.lotfi/Samples~/NpcBrain/Resources/npc-brain.fll`),
so runners resolve `conformance/` + path (the C# test project links that file to the same relative place in its
output). `generators/Lotfi.GoldenGen` writes the `lotfi-*` files and `conformance/REPORT.md` (from an
actual run: per tool the suites, compared/excluded values, the largest |Δ| in compatibility mode, and the tool's
distance from Lotfi's exact result; plus a validation of the exact mode against brute-force integration).

---

## 5. C++ core

Header-only C++17 in `unreal/Lotfi/Source/Lotfi/Public/lotfi/`, namespace `lotfi`. No exceptions, no RTTI, no
dependencies beyond the standard library; compiles cleanly with `-Wall -Wextra -Wshadow -Werror -fno-exceptions
-fno-rtti` and inside Unreal (avoid identifiers that clash with UE/Windows macros: `check`, `verify`, `ensure`,
`TEXT`, `PI`, `min`/`max` unparenthesised, `IN`/`OUT`, `interface`). It is a *runtime*: parse `.fll` → immutable
engine → evaluate, with the same semantics as §2.4–2.5 including the exact pipeline. `cpp/CMakeLists.txt` builds the
tests that replay `conformance/golden/*.json`.

---

## 6. Quality bar

- Unit tests for every membership function (values + PWL exactness + inverse), every norm/hedge (axioms: commutativity,
  boundary conditions, monotonicity on random samples), parser (positive, negative, error positions, suggestions,
  round-trip), exact PWL algebra (hand-computed cases **and** randomized cross-checks against brute-force sampling
  with 10⁶ points), engine semantics, thread-safety (parallel evaluation equals sequential), zero-allocation
  (`GC.GetAllocatedBytesForCurrentThread` delta is 0 on the span path after warm-up).
- Every public member has XML documentation. No `TODO`/`HACK` left behind. No dead code.
- Documentation states only what was run and verified.
