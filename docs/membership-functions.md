# Membership functions

18 shapes, two Sugeno consequent types and a delegate wrapper. Parameter order and formulas follow FuzzyLite's term
definitions (the `.fll` format), with exact comparisons. Every shape takes an optional height *h* (default 1) that
multiplies its value.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/membership-gallery-dark.svg">
  <img alt="Eighteen small plots, one per membership-function shape on the range 0 to 10, each with the builder call that creates it." src="images/membership-gallery-light.svg">
</picture>

Each shape on [0, 10] with the builder call that creates it; open circles mark the breakpoints of the six
piecewise-linear shapes, which are defuzzified exactly.

## Usage

Each shape has a builder method inside `.Input(...)` / `.Output(...)`. The same functions exist as `MembershipFunction`
factories (and as classes in `Lotfi.Membership`), to add with `.Term(name, function)` or to evaluate directly:

```csharp
using Lotfi;
using Lotfi.Membership;

var system = FuzzySystem.Mamdani()
    .Input("temperature", -10, 40, v => v
        .Trapezoid("cold", double.NegativeInfinity, double.NegativeInfinity, 5, 12)   // open left shoulder
        .Gaussian("mild", center: 18, sigma: 4)
        .Ramp("hot", 24, 32)
        .Term("muggy", MembershipFunction.Bell(30, width: 4, slope: 3, height: 0.8)))
    .Output("fan", 0, 100, v => v
        .Triangle("low", 0, 0, 50)
        .Triangle("high", 50, 100, 100)
        .Discrete("boost", (60, 0), (80, 1), (100, 1)))
    .Rules("""
        if temperature is cold or temperature is mild then fan is low
        if temperature is hot then fan is high
        if temperature is muggy then fan is boost
        """)
    .Build();

Gaussian mild = MembershipFunction.Gaussian(18, 4);
Console.WriteLine($"{mild.Evaluate(20):F4} {mild.IsPiecewiseLinear} {mild}");
Console.WriteLine($"{system.Evaluate(29.0).Value:F3}");
```

```text
0.8825 False Gaussian 18 4
79.872
```

## Reference

- *h* is the height; `.fll` writes it as an optional last parameter.
- **Exact**: the shape is piecewise-linear, so the [exact pipeline](defuzzification.md) uses it as is when it is an
  output term. Other shapes are replaced by an adaptive interpolant under `Integration.Auto`.
- **Tsukamoto**: the shape is monotonic and can be a Tsukamoto consequent.

### Piecewise-linear shapes

| Shape | Builder | Definition | `.fll` | `.fis` | Exact | Tsukamoto |
|---|---|---|---|---|:---:|:---:|
| Triangle | `Triangle(name, a, b, c)` | 0 outside [a, c]; *h* at b; linear in between | `Triangle a b c` | `trimf [a b c]` | yes | no |
| Trapezoid | `Trapezoid(name, a, b, c, d)` | 0 outside [a, d]; *h* on [b, c]; linear in between | `Trapezoid a b c d` | `trapmf [a b c d]` | yes | no |
| Rectangle | `Rectangle(name, start, end)` | *h* on the closed interval between the ends (either order), 0 elsewhere | `Rectangle s e` | — | yes | no |
| Ramp | `Ramp(name, start, end)` | 0 at `start`, linear to *h* at `end`, constant beyond; falling when end < start | `Ramp s e` | `linsmf [s e]` (rising), `linzmf [e s]` (falling) | yes | yes |
| Binary | `Binary(name, start, direction)` | *h* for x ≥ start when direction > start (x ≤ start when direction < start), 0 elsewhere | `Binary s d` | — | yes | no |
| Discrete | `Discrete(name, (x, y), …)` | the points joined by straight lines, constant beyond the first and last point | `Discrete x1 y1 x2 y2 …` | — | yes | no |

- Triangle: a ≤ b ≤ c, b finite; a = −∞ or c = +∞ give open shoulders (the value is *h* on that side).
- Trapezoid: a ≤ b ≤ c ≤ d; open shoulders with a = b = −∞ or c = d = +∞ (or just an infinite outer vertex).
- Coincident vertices make jumps; at a jump the value is the **largest** one: `Triangle(0, 0, 5)` is *h* at 0,
  `Rectangle(2, 4)` is *h* at 4, a repeated x in `Discrete` takes the larger y.
- Ramp needs start ≠ end; Binary needs direction ≠ start (typically ±∞); Discrete needs at least one point, x
  non-decreasing and y ≥ 0. The builder's `Discrete(name, points, height)` overload takes a height.

### Smooth shapes

sig(x; i, s) = 1 / (1 + e^(−s(x − i))) is the logistic function; t is the position inside a spline's interval.

| Shape | Builder | Definition | `.fll` | `.fis` | Tsukamoto |
|---|---|---|---|---|:---:|
| Gaussian | `Gaussian(name, center, sigma)` | *h*·exp(−(x − c)² / 2σ²) | `Gaussian c σ` | `gaussmf [σ c]` | no |
| GaussianProduct | `GaussianProduct(name, c1, σ1, c2, σ2)` | left Gaussian (c1, σ1) below c1, right Gaussian (c2, σ2) above c2, their product × *h* (1 in between when c1 ≤ c2) | `GaussianProduct c1 σ1 c2 σ2` | `gauss2mf [σ1 c1 σ2 c2]` | no |
| Bell | `Bell(name, center, width, slope)` | *h* / (1 + \|(x − c)/w\|^(2s)) | `Bell c w s` | `gbellmf [w s c]` | no |
| Sigmoid | `Sigmoid(name, inflection, slope)` | *h*·sig(x; i, s) | `Sigmoid i s` | `sigmf [s i]` | yes (s ≠ 0) |
| SigmoidDifference | `SigmoidDifference(name, left, rising, falling, right)` | *h*·\|sig(x; left, rising) − sig(x; right, falling)\| | `SigmoidDifference l r f rt` | `dsigmf [r l f rt]` ¹ | no |
| SigmoidProduct | `SigmoidProduct(name, left, rising, falling, right)` | *h*·sig(x; left, rising)·sig(x; right, falling) | `SigmoidProduct l r f rt` | `psigmf [r l f rt]` | no |
| ZShape | `ZShape(name, start, end)` | *h* up to start, quadratic spline down to 0 at end, 0 beyond: *h*(1 − 2t²) then 2*h*(1 − t)², t = (x − start)/(end − start) | `ZShape s e` | `zmf [s e]` | yes (start < end) |
| SShape | `SShape(name, start, end)` | the mirror image: 0 up to start, spline up to *h* at end | `SShape s e` | `smf [s e]` | yes (start < end) |
| PiShape | `PiShape(name, a, b, c, d)` | *h*·S(x; a, b)·Z(x; c, d) | `PiShape a b c d` | `pimf [a b c d]` | no |
| Cosine | `Cosine(name, center, width)` | *h*/2·(1 + cos(2π(x − c)/w)) on [c − w/2, c + w/2], 0 elsewhere | `Cosine c w` | — | no |
| Concave | `Concave(name, inflection, end)` | for i ≤ e: *h*(e − i)/(2e − i − x) below e, *h* from e on (mirrored for i > e); *h*/2 at i | `Concave i e` | — | yes (i ≠ e) |
| Spike | `Spike(name, center, width)` | *h*·exp(−\|10(x − c)/w\|) | `Spike c w` | — | no |

¹ `dsigmf` is read as the absolute difference, as MATLAB R2026b and FuzzyLite define it. GNU Octave's toolkit clamps
the difference to [0, 1] instead; the two agree wherever the first sigmoid is the larger one, and the region where
they differ is a [deviation](conformance.md#deviations).

- Gaussian, GaussianProduct: σ > 0. Bell, Spike: width ≠ 0. Cosine: width > 0. ZShape, SShape: start ≤ end (equal
  ends give a step). PiShape: a ≤ b and c ≤ d.
- `.fis` reading rejects `smf`, `pimf`, `linsmf`, `linzmf` with a ≥ b and `zmf` with a > b: MATLAB turns those into
  steps that the FuzzyLite shapes do not reproduce.
- `.fis` has no height and no Rectangle, Binary, Discrete, Cosine, Concave or Spike; writing such a term to `.fis`
  fails with a message naming it. `.fll` stores every type except `Custom`.

### Sugeno consequents and custom functions

| Type | Builder | Meaning | `.fll` | `.fis` |
|---|---|---|---|---|
| Constant | `Constant(name, value)` (Sugeno outputs) | the rule's output value | `Constant v` | `constant [v]` |
| Linear | `Linear(name, coefficients, constant)` (Sugeno outputs) | Σ cᵢ·xᵢ + k over the inputs in declared order | `Linear c1 … cn k` | `linear [c1 … cn k]` |
| Custom | `Custom(name, x => …)` | any function; must be pure, thread-safe, finite and ≥ 0 | — | — |

`Build()` rejects `Constant` and `Linear` anywhere but as Sugeno output terms.

## Validation

Constructors check their parameters; the builders rethrow problems as `FuzzyDefinitionException`s naming the variable
and the term ([Diagnostics](diagnostics.md)). No NaN anywhere; heights finite and ≥ 0; infinities only for the
FuzzyLite shoulders above (Triangle and Trapezoid outer vertices, Binary's direction); orderings as listed.

## Custom shapes

A `Custom` term wraps a delegate. For a reusable shape, derive from `MembershipFunction`:

```csharp
using Lotfi;

var system = FuzzySystem.Mamdani()
    .Input("x", 0, 10, v => v
        .Custom("near_five", x => Math.Max(0, 1 - Math.Abs(x - 5) / 3))
        .Term("hump", new Hump(center: 5, halfWidth: 2)))
    .Output("y", 0, 1, v => v.Triangle("high", 0, 1, 1))
    .Rules("if x is near_five and x is hump then y is high")
    .Build();

Console.WriteLine($"{system.Evaluate(5.5).Value:F4}");

/// <summary>An inverted parabola of the given half width.</summary>
sealed class Hump(double center, double halfWidth) : MembershipFunction
{
    public override string TypeName => "Hump";

    public override IReadOnlyList<double> Parameters => [center, halfWidth];

    public override double Evaluate(double x) =>
        double.IsNaN(x) ? double.NaN : Math.Max(0, 1 - ((x - center) / halfWidth) * ((x - center) / halfWidth));
}
```

```text
0.6587
```

- Implementations must be pure and thread-safe and return finite values ≥ 0 (NaN in, NaN out).
- Override `IsPiecewiseLinear` (and `ToPiecewiseLinear`) to join the exact pipeline as an output term; override
  `IsMonotonic` and `Inverse` to serve as a Tsukamoto consequent.
- Smooth custom output terms are approximated like the built-in smooth shapes. The interpolant probes 64 uniform seeds
  and refines where needed, so a feature narrower than the probe spacing can be missed
  ([details](defuzzification.md#smooth-output-terms)).
- Custom functions cannot be written to `.fll` or `.fis`.
