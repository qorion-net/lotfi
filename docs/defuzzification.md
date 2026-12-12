# Defuzzification

A Mamdani output ends as a fuzzy set, the aggregation of its rules' implied sets; a defuzzifier reduces it to one
number. Lotfi builds that set exactly as a piecewise-linear function whenever possible and integrates it in closed
form. The normative text is section 2.4 of the [design specification](design/SPEC.md).

## Defuzzifiers

| Defuzzifier | Result | Kind |
|---|---|---|
| `Defuzzifier.Centroid(integration?)` | x-coordinate of the centre of area | Mamdani |
| `Defuzzifier.Bisector(integration?)` | the x that splits the area in half | Mamdani |
| `Defuzzifier.MeanOfMaxima(integration?)` | mean of the points where the set is maximal | Mamdani |
| `Defuzzifier.SmallestOfMaxima(integration?)` | smallest such point | Mamdani |
| `Defuzzifier.LargestOfMaxima(integration?)` | largest such point | Mamdani |
| `Defuzzifier.WeightedAverage` | Σ wᵢzᵢ / Σ wᵢ | Sugeno, Tsukamoto |
| `Defuzzifier.WeightedSum` | Σ wᵢzᵢ | Sugeno, Tsukamoto |

The integration says how a Mamdani defuzzifier reads the aggregated set:

| Integration | Meaning |
|---|---|
| `Integration.Auto` (default) | Exact when the operators allow it; smooth output terms become adaptive interpolants; operators without an exact form fall back to `Midpoint(1024)` |
| `Integration.Exact` | Exact or nothing: `Build()` throws if any part of the output cannot be integrated exactly |
| `Integration.Midpoint(n)` | FuzzyLite-compatible sampling at n cell midpoints (pyfuzzylite 8.0.6) |
| `Integration.Riemann(n)` | MATLAB-compatible sampling at n points including both ends (MATLAB R2026b `evalfis`; also matches the Octave fuzzy-logic-toolkit 0.6.2 suites) |
| `Integration.Trapezoid(n)` | scikit-fuzzy-compatible: the polygon through n points including both ends (scikit-fuzzy 0.5.0) |

- Sampled schemes accept 2 ≤ n ≤ 1,000,000; the samples are tabulated at `Build()`.
- Set the defuzzifier for the whole system with `FuzzySystemBuilder.Defuzzifier(...)` or per output with
  `OutputVariableBuilder.Defuzzifier(...)`.

For the tipper at service 3, food 8, every defuzzifier is exact:

```csharp
foreach (var defuzzifier in new[] { Defuzzifier.Centroid(), Defuzzifier.Bisector(), Defuzzifier.MeanOfMaxima(),
             Defuzzifier.SmallestOfMaxima(), Defuzzifier.LargestOfMaxima() })
{
    FuzzySystem variant = tipper.ToBuilder().Defuzzifier(defuzzifier).Build();
    Console.WriteLine($"{defuzzifier.Name,-17} {variant.Evaluate(3.0, 8.0).Value:F6}");
}
```

```text
Centroid          18.005891
Bisector          18.027906
MeanOfMaximum     25.000000
SmallestOfMaximum 22.500000
LargestOfMaximum  27.500000
```

## Exactly integrable systems

An output is exactly integrable when all three hold:

1. every output term a rule concludes is **piecewise-linear**: `Triangle`, `Trapezoid`, `Rectangle`, `Ramp`,
   `Binary`, `Discrete`, or your own `MembershipFunction` that reports `IsPiecewiseLinear`;
2. the **implication** is `Minimum` (clip), `AlgebraicProduct` (scale) or `BoundedDifference` (Łukasiewicz);
3. the **aggregation** is `Maximum`, `BoundedSum` or `UnboundedSum`.

Only the built-in operator instances count; a custom subclass is never exact. Input terms, conjunction and
disjunction do not matter; they only produce the activations. With `Integration.Exact`, a violation is a build error:

```csharp
using Lotfi;

try
{
    FuzzySystem.Mamdani()
        .Input("x", 0, 1, v => v.Triangle("a", 0, 0, 1))
        .Output("y", 0, 1, v => v.Gaussian("g", 0.5, 0.1))
        .Defuzzifier(Defuzzifier.Centroid(Integration.Exact))
        .Rule("if x is a then y is g")
        .Build();
}
catch (FuzzyDefinitionException exception)
{
    Console.WriteLine(exception.Message);
}
```

```text
Output 'y' uses Integration.Exact, but term 'g' (Gaussian) is not piecewise-linear; use Integration.Auto to approximate it, or a piecewise-linear term.
```

## The exact pipeline

### Piecewise-linear sets

`PiecewiseLinear` is an immutable function of straight segments `(x₀, y₀) → (x₁, y₁)` with non-decreasing x and
finite y ≥ 0.

- Two consecutive points with the same x form a **jump** (the edge of a `Rectangle`, or `Triangle(0, 0, 5)` at 0);
  the value at a jump is the largest y there.
- The function is **zero outside** its first and last breakpoint, so operands may have different domains.

Every operation the pipeline needs maps piecewise-linear functions to piecewise-linear functions:

| Operation | Formula | Used for |
|---|---|---|
| `f.ClipAt(α)` | min(α, f) | Minimum implication |
| `f.Scale(α)` | α·f | AlgebraicProduct implication |
| `f.BoundedDifference(α)` | max(0, f + α − 1) | BoundedDifference implication |
| `PiecewiseLinear.Max(f, g)` | upper envelope | Maximum aggregation |
| `PiecewiseLinear.Add(f, g)` | f + g | UnboundedSum aggregation |
| `PiecewiseLinear.BoundedSum(f, g)` | min(1, f + g) | BoundedSum aggregation |

- Clip, scale and the Łukasiewicz difference are one per-breakpoint transform, `u = clamp(scale·y + offset, lower,
  upper)`. Where a segment crosses a bound, the crossing point is computed and inserted.
- `Max` inserts the intersection of two segments wherever their difference changes sign.
- Nothing is lost on the way: the result is the true aggregated set, up to floating-point rounding of the inserted
  points.
- The order is FuzzyLite's: `aggregation(…aggregation(aggregation(0, I₁), I₂)…, Iₙ)` over the implied sets Iᵢ of the
  fired rules.
- With `Maximum` aggregation and any of the three exact implications, rules that conclude the same term are first
  merged by their largest activation. This is exact because each implication is monotonic in the activation.
- A term that reaches beyond the output range (possible only for a user function) is first restricted to the range.

The set `Explain` reports for the tipper, and statistics computed from it:

```csharp
PiecewiseLinear set = tipper.Explain(("service", 3.0), ("food", 8.0)).Outputs[0].AggregatedSet!;
Console.WriteLine(string.Join(" ", Enumerable.Range(0, set.Count).Select(i => $"({set[i].X:0.###}, {set[i].Y:0.###})")));
Console.WriteLine($"area {set.Area():F6}  centroid {set.Centroid():F6}  bisector {set.Bisector():F6}");
```

```text
(0, 0) (0.677, 0.135) (9.323, 0.135) (10, 0) (12.056, 0.411) (17.944, 0.411) (20, 0) (22.5, 0.5) (27.5, 0.5) (30, 0)
area 8.277831  centroid 18.005891  bisector 18.027906
```

The operations are public (`PiecewiseLinear.FromPoints`, `ClipAt`, `Max`, …), so the same set can be built by hand;
the [maxima](#maxima) example below does that.

### Closed-form integrals

On a segment from (x₀, y₀) to (x₁, y₁) the area is (x₁ − x₀)(y₀ + y₁)/2 and the first moment is
(x₁ − x₀)(x₀(2y₀ + y₁) + x₁(y₀ + 2y₁))/6 (taken about the middle of the support, for accuracy). Summed over the
segments:

- **Centroid** = moment / area.
- **Bisector**: accumulate segment areas until the total crosses half, then solve the quadratic for the crossing point
  inside that segment. If the half-area point falls on an interval where the set is zero, every point of it is a
  bisector; Lotfi returns its midpoint. Two halves that differ by less than 10⁻¹² of the area count as equal, so
  rounding cannot turn such a tie into a point just inside one of the lobes.
- **Tiny sets.** Centroid and bisector do not depend on the scale of the set, so a set whose peak is below 2⁻⁵⁰⁰ is
  rescaled exactly (by a power of two) first. Denormal activations neither lose precision nor underflow to a zero
  area, which would wrongly return the default.
- A set with zero area gives NaN internally, and the output's default applies (for every defuzzifier).

### Maxima

- The maxima defuzzifiers use the **essential supremum**: only segments of positive width count, so a zero-width spike
  or the extra value at a jump between two touching rectangles is ignored.
- The maximum M is the largest value at either end of a positive-width segment. With a relative tolerance of 10⁻¹²
  (y ≥ M − 10⁻¹²·M), the maxima are the positive-width segments at M (intervals) and the segment ends at M (isolated
  points, such as a triangle's apex).
- *Mean of maxima* is the length-weighted mean of the intervals if there are any, otherwise the mean of the isolated
  points; *smallest* and *largest* are the first and last such point.

The maxima are **discontinuous** in the activations by definition. Two plateaus within the tolerance count as one
maximum; lowering one slightly moves the result to the other:

```csharp
using Lotfi;

var left = PiecewiseLinear.FromPoints((0, 0), (0, 1), (2, 1), (2, 0));      // a rectangle on [0, 2]
var right = PiecewiseLinear.FromPoints((8, 0), (8, 1), (10, 1), (10, 0));   // a rectangle on [8, 10]

Console.WriteLine(PiecewiseLinear.Max(left, right).MaximaMean());
Console.WriteLine(PiecewiseLinear.Max(left.ClipAt(1 - 1e-9), right).MaximaMean());
```

```text
5
9
```

Use the centroid or bisector when the output must vary continuously.

### Accuracy

The operations are exact in real arithmetic; in floating point the only error is the rounding of each computed
breakpoint, intersection and sum. [Conformance](conformance.md#method) checks the results against an independent
brute-force integration.

## Smooth output terms

Under `Integration.Auto`, an output whose operators are exact but whose terms include smooth shapes (Gaussian, Bell,
Sigmoid, …, or a `Custom` function) still uses the exact pipeline. At `Build()` each smooth term is replaced by a
piecewise-linear **interpolant**; from then on every clip, intersection and integral is exact, and the only error is
the interpolation error.

The interpolant is deterministic, so a port can reproduce it bit for bit:

1. **Seeds**: 64 uniform points on the output range plus its upper end, plus the shape's characteristic points inside
   the range (centre and inflection points of a Gaussian, half-height points of a Bell, inflection and shoulders of a
   sigmoid, knots of a spline, …).
2. **Tolerance**: 2⁻¹⁸ ≈ 3.8·10⁻⁶ times the largest seed value.
3. **Refinement**: each segment is probed at its quarter points; a segment that deviates from its chord by more than
   the tolerance is split at its midpoint. Passes repeat until no segment needs splitting, a segment is narrower than
   2⁻⁴⁰ of the range, or the next pass would exceed 4,096 segments.

- Measured on the built-in shapes (narrow Gaussians with σ = 2·10⁻⁴ of the range, steep sigmoids, bells with slope 20,
  ranges near 10⁶), the maximum deviation stays within 1.1 times the tolerance, with 300 to 1,400 segments per term.
- The tolerance is checked only at the probe points: a feature of a custom function narrower than the probe spacing
  can be missed, and a jump is located only to within the minimum width.

```csharp
using Lotfi;

FuzzySystem Build(Integration integration) => FuzzySystem.Mamdani()
    .Input("x", 0, 10, v => v.Ramp("low", 10, 0).Ramp("high", 0, 10))
    .Output("y", 0, 100, v => v
        .Gaussian("narrow", 30, 0.2)
        .Gaussian("wide", 60, 15))
    .Defuzzifier(Defuzzifier.Centroid(integration))
    .Rules("""
        if x is low then y is narrow
        if x is high then y is wide
        """)
    .Build();

Console.WriteLine($"Auto            {Build(Integration.Auto).Evaluate(4.0).Value:F7}");
Console.WriteLine($"Midpoint(10^6)  {Build(Integration.Midpoint(1_000_000)).Evaluate(4.0).Value:F7}");
Console.WriteLine($"Midpoint(100)   {Build(Integration.Midpoint(100)).Evaluate(4.0).Value:F7}");
```

```text
Auto            59.3736077
Midpoint(10^6)  59.3736705
Midpoint(100)   59.7206326
```

Midpoint sampling has converged here (250,000, 500,000 and 1,000,000 samples agree to 3·10⁻⁸): `Auto` is off by
6.3·10⁻⁵ on a range of 100, 100 samples by 0.35.

When the implication or aggregation has no exact form (for example `AlgebraicSum` aggregation), `Integration.Auto`
samples with `Midpoint(1024)` instead.

## Compatibility schemes

The sampled schemes reproduce other tools bit for bit; they are not more accurate. Each lives in its own class
(`src/Lotfi/Engine/Sampling/*Scheme.cs`) whose documentation names the tool version it matches, and each is verified
by that tool's golden suites ([Conformance](conformance.md)). Memberships are tabulated on the grid at `Build()`;
evaluation applies implication and aggregation sample by sample (`implication(α, μ)`,
`aggregation(accumulated, implied)`, starting from 0), then the scheme's quadrature.

| Scheme | Grid | Centroid | Bisector | Maxima | Matches |
|---|---|---|---|---|---|
| `Midpoint(n)` | min + (i + ½)·(max − min)/n, i = 0…n−1 | Σxμ / Σμ | mean x of every sample whose \|cumulative/total − ½\| is minimal | samples with μ > 0 equal to the largest | pyfuzzylite 8.0.6 (`.fll` `Centroid n`) |
| `Riemann(n)` | min + (i·(max − min))/(n − 1), i = 0…n−1 | Σxμ / Σμ | the first sample at which the running sum reaches half of Σμ | samples equal to the largest; smallest/largest of maxima by \|x\| | MATLAB R2026b `evalfis` (`.fis`, default n = 101) |
| `Trapezoid(n)` | numpy `linspace`, both ends included | centre of area of the polygon through the samples | solved in the first segment reaching half | samples equal to the largest | scikit-fuzzy 0.5.0 `defuzz` |

- `Riemann(n)` follows MATLAB's `evalfis`, including two MATLAB definitions: the bisector stops at the first sample
  that reaches half the total (on a gap whose left part holds exactly half, the last sample before the gap), and the
  smallest and largest of maxima pick the maximum sample with the smallest or largest |x| (maxima at −20 and 0:
  smallest 0). The exact mode keeps the gap midpoint and the smallest or largest x.
- The Octave toolkit differs from MATLAB in the last bits of the grid and in its bisector rule (it also returns a
  sample *index*); on the Octave suites the results agree within their tolerance.
- scikit-fuzzy 0.5.0 misreads the area before a segment that follows a zero-membership gap; Lotfi uses the true area,
  and the affected cases are on the [deviation list](../conformance/deviations.json).
- When no sample is positive, every scheme returns NaN internally and the output default applies (the tools
  themselves differ here: NaN, range statistics or an exception).

The cost of sampling, for the tipper at service 3, food 8:

```csharp
foreach (var integration in new[] { Integration.Exact, Integration.Midpoint(100), Integration.Riemann(101),
             Integration.Trapezoid(101), Integration.Midpoint(1000) })
{
    FuzzySystem variant = tipper.ToBuilder().Defuzzifier(Defuzzifier.Centroid(integration)).Build();
    Console.WriteLine($"{integration,-15} {variant.Evaluate(3.0, 8.0).Value:F6}");
}
```

```text
Exact           18.005891
Midpoint(100)   18.006982
Riemann(101)    18.005931
Trapezoid(101)  18.005931
Midpoint(1000)  18.005873
```

- `Riemann(101)` and `Trapezoid(101)` agree here (to 10⁻¹⁴): on a uniform grid whose end samples are zero, the
  polygon's centre of area equals Σxμ / Σμ.
- Over whole input grids, 100-point sampling errs by about 10⁻³ of the output range on these models and 1,000 points
  by about 10⁻⁵ ([benchmark tables](../benchmarks/README.md)).
- Bisector and maxima are sample positions: their error is up to a sample spacing, and they jump near gaps and
  near-equal maxima.

## Weighted defuzzifiers

Sugeno and Tsukamoto outputs are not fuzzy sets. `WeightedAverage` and `WeightedSum` combine each fired consequent's
value with its activation as the weight; Σ wᵢ = 0 gives the output default. See [Inference](inference.md).
