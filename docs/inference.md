# Inference

What `Evaluate` computes. The normative text is sections 2.4 and 2.5 of the [design specification](design/SPEC.md);
[Concepts](concepts.md) has the intuition.

## Kinds

| | Mamdani | Takagi–Sugeno | Tsukamoto |
|---|---|---|---|
| Start with | `FuzzySystem.Mamdani()` | `FuzzySystem.Sugeno()` | `FuzzySystem.Tsukamoto()` |
| Output terms | fuzzy sets (any shape except `Constant`/`Linear`) | `Constant` and `Linear` | monotonic: `Ramp`, `Sigmoid`, `SShape`, `ZShape`, `Concave` (height > 0) |
| A rule contributes | its consequent set, shaped by the implication | the value of its consequent | the point where its consequent reaches the activation |
| Default `and` / `or` | Minimum / Maximum | AlgebraicProduct / AlgebraicSum | Minimum / Maximum |
| Default implication / aggregation | Minimum / Maximum | AlgebraicProduct / UnboundedSum (informational) | Minimum / Maximum (informational) |
| Default defuzzifier | `Centroid(Integration.Auto)` | `WeightedAverage` | `WeightedAverage` |
| Allowed defuzzifiers | Centroid, Bisector, Mean/Smallest/LargestOfMaxima | WeightedAverage, WeightedSum | WeightedAverage, WeightedSum |

- `Build()` checks the output terms and the defuzzifier against the kind.
- The builder sets the operators (`And`, `Or`, `Implication`, `Aggregation`, `Defuzzifier`) and exposes them as
  `Conjunction`, `Disjunction`, `ImplicationNorm`, `AggregationNorm` and `DefaultDefuzzifier`.
- Aggregation and defuzzifier can also be set per output.

## Evaluation

1. **NaN.** If any input is NaN, every output is NaN (no exception). `Evaluate` and `Explain` check this first.
2. **Out-of-range inputs** follow each input's `OutOfRangePolicy`: `Clamp` (default) clamps to `[Min, Max]`, `Allow`
   evaluates the membership functions outside the range, `Throw` raises `ArgumentOutOfRangeException` (parameter
   `inputs`). Inputs read from `.fis` use `Allow`, as MATLAB's `evalfis` does ([File formats](file-formats.md#fidelity)).
3. **Fuzzify** the (variable, term) pairs that rules reference.
4. **Antecedents.** A proposition's degree is its term's membership with the hedges applied right to left; `and` uses
   the conjunction T-norm, `or` the disjunction S-norm, `and` before `or`, chains folded from the left. A rule's
   **activation** is its antecedent degree times its weight.
5. **Consequents and defuzzification**, by kind:
   - **Mamdani.** Each consequent `out is term` of a rule with activation α > 0 yields the implied set
     `implication(α, term)`; rules with α ≤ 0 are skipped (they cannot change the result for any norm). The
     aggregated set folds the aggregation operator over the implied sets, starting from the empty set; the
     defuzzifier turns it into a number ([Defuzzification](defuzzification.md)).
   - **Sugeno.** Each fired consequent contributes zᵢ: the constant, or Σ cⱼ·xⱼ + k over the (policy-adjusted)
     inputs. `WeightedAverage` = Σ wᵢzᵢ / Σ wᵢ, `WeightedSum` = Σ wᵢzᵢ, over every fired consequent (FuzzyLite 6 and
     MATLAB semantics; pyfuzzylite 8 first merges consequents on the same term, and MATLAB also counts a fired rule
     that leaves the output out as a 0, both documented [deviations](conformance.md#deviations)).
   - **Tsukamoto.** zᵢ is the term's inverse at the activation, `term.Inverse(wᵢ, Min, Max)`, combined by the same
     weighted average or sum. The degree is limited to [0, height] and the point to the output range, so asymptotic
     shapes (Sigmoid, Concave) map to a range end.
6. **Default.** When no rule concluding an output fired, or the aggregated set has no area (Σ wᵢ = 0 for weighted
   outputs), the output is its `DefaultValue`: the middle of the range unless set with `Default(value)`. An output
   that no rule targets always returns its default.
7. **Clamping.** With `ClampToRange()` the result, including the default, is clamped to `[Min, Max]`; NaN stays NaN.

```csharp
using Lotfi;

var heater = FuzzySystem.Mamdani()
    .Input("temperature", 0, 30, v => v
        .Ramp("cold", 15, 5)
        .OutOfRange(OutOfRangePolicy.Clamp))           // the default
    .Output("power", 0, 100, v => v
        .Triangle("high", 50, 100, 100)
        .Default(0))                                   // when no rule fires
    .Rule("if temperature is cold then power is high")
    .Build();

Console.WriteLine($"{heater.Evaluate(-40.0).Value:F3}");    // clamped to 0: fully cold
Console.WriteLine($"{heater.Evaluate(25.0).Value:F3}");     // nothing fires: the default
Console.WriteLine(heater.Evaluate(double.NaN).Value);       // NaN in, NaN out
```

```text
83.333
0.000
NaN
```

## Takagi–Sugeno

```csharp
using Lotfi;

var tipper = FuzzySystem.Sugeno()
    .Input("service", 0, 10, v => v
        .Gaussian("poor", 0, 1.5).Gaussian("good", 5, 1.5).Gaussian("excellent", 10, 1.5))
    .Input("food", 0, 10, v => v
        .Trapezoid("rancid", 0, 0, 1, 3).Trapezoid("delicious", 7, 9, 10, 10))
    .Output("tip", 0, 30, v => v
        .Constant("cheap", 5)
        .Constant("average", 15)
        .Linear("generous", [1.0, 1.0], 5))      // service + food + 5, coefficients in input order
    .Rules("""
        if service is poor or food is rancid then tip is cheap
        if service is good then tip is average
        if service is excellent or food is delicious then tip is generous
        """)
    .Build();

Console.WriteLine($"{tipper.Evaluate(3.0, 8.0).Value:F4}");
```

```text
14.1845
```

Activations 0.135, 0.411 and 0.500 (AlgebraicSum for `or`: 0.000019 + 0.5 − 0.000019·0.5); consequents 5, 15 and
3 + 8 + 5 = 16; result (0.135·5 + 0.411·15 + 0.500·16) / 1.046.

## Tsukamoto

```csharp
using Lotfi;

var valve = FuzzySystem.Tsukamoto()
    .Input("level", 0, 100, v => v.Ramp("low", 60, 20).Ramp("high", 40, 80))
    .Output("opening", 0, 1, v => v
        .ZShape("close", 0.2, 0.8)        // decreasing
        .SShape("open", 0.2, 0.8))        // increasing
    .Rules("""
        if level is high then opening is close
        if level is low then opening is open
        """)
    .Build();

foreach (double level in new[] { 10.0, 50.0, 70.0 })
{
    Console.WriteLine($"level {level,3}: opening {valve.Evaluate(level).Value:F4}");
}
```

```text
level  10: opening 0.8000
level  50: opening 0.5000
level  70: opening 0.4121
```

## Operators

FuzzyLite definitions; `Name` is the FuzzyLite class name used in `.fll` files.

| T-norm (`and`, implication) | T(a, b) | Exact as implication |
|---|---|:---:|
| `TNorm.Minimum` | min(a, b) | yes |
| `TNorm.AlgebraicProduct` | a·b | yes |
| `TNorm.BoundedDifference` | max(0, a + b − 1) | yes |
| `TNorm.DrasticProduct` | min(a, b) if max(a, b) = 1, else 0 | no |
| `TNorm.EinsteinProduct` | a·b / (2 − (a + b − a·b)) | no |
| `TNorm.HamacherProduct` | a·b / (a + b − a·b), 0 when a + b = 0 | no |
| `TNorm.NilpotentMinimum` | min(a, b) if a + b > 1, else 0 | no |

| S-norm (`or`, aggregation) | S(a, b) | Exact as aggregation |
|---|---|:---:|
| `SNorm.Maximum` | max(a, b) | yes |
| `SNorm.BoundedSum` | min(1, a + b) | yes |
| `SNorm.UnboundedSum` | a + b (not bounded to 1) | yes |
| `SNorm.AlgebraicSum` | a + b − a·b | no |
| `SNorm.DrasticSum` | max(a, b) if min(a, b) = 0, else 1 | no |
| `SNorm.EinsteinSum` | (a + b) / (1 + a·b) | no |
| `SNorm.HamacherSum` | (a + b − 2a·b) / (1 − a·b), 1 when a·b = 1 | no |
| `SNorm.NilpotentMaximum` | max(a, b) if a + b < 1, else 1 | no |
| `SNorm.NormalizedSum` | (a + b) / max(1, a + b) | no |

- The last column matters only for Mamdani outputs: the [exact pipeline](defuzzification.md#exactly-integrable-systems)
  needs an exact implication and an exact aggregation. Conjunction and disjunction can be anything.
- Degrees above 1 (terms with height > 1, `UnboundedSum`, custom operators or hedges) are allowed and behave as in
  FuzzyLite: the aggregated set is `aggregation(…aggregation(aggregation(0, I₁), I₂)…)`, so `BoundedSum` clips even
  the first implied set at 1.

### Custom operators

Derive from `TNorm` or `SNorm` (stateless and thread-safe). Custom operators are never treated as exact; under
`Integration.Auto` a Mamdani output with a custom implication or aggregation is sampled with `Midpoint(1024)`.

```csharp
using Lotfi;

var system = FuzzySystem.Mamdani()
    .And(new YagerAnd(p: 2))
    .Input("a", 0, 1, v => v.Ramp("high", 0, 1))
    .Input("b", 0, 1, v => v.Ramp("high", 0, 1))
    .Output("y", 0, 1, v => v.Triangle("high", 0, 1, 1))
    .Rule("if a is high and b is high then y is high")
    .Build();

Console.WriteLine($"{system.Evaluate(0.9, 0.8).Value:F4}");

/// <summary>The Yager T-norm: max(0, 1 − ((1 − a)^p + (1 − b)^p)^(1/p)).</summary>
sealed class YagerAnd(double p) : TNorm($"Yager{p}")
{
    public override double Compute(double a, double b) =>
        Math.Max(0, 1 - Math.Pow(Math.Pow(1 - a, p) + Math.Pow(1 - b, p), 1 / p));
}
```

```text
0.6530
```

## Calling conventions

- Named overloads (`Evaluate(("x", 1.0), …)`, `Evaluate(IReadOnlyDictionary<string, double>)`) need exactly one value
  per input; an unknown, repeated or missing name throws `ArgumentException` (with a suggestion for misspellings).
- Positional overloads take values in declared input order. The span overloads require
  `inputs.Length == Inputs.Count` and `outputs.Length >= Outputs.Count`.
- A system is immutable and thread-safe; [Performance](performance.md) covers workspaces and threads.
