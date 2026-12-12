# Getting started

## Install

```sh
dotnet add package Lotfi
```

Targets `net10.0`, `net8.0` and `netstandard2.1`; no dependencies. The snippets assume a `dotnet new console` project
(implicit usings, C# 12 or later). For Unity, install the [Unity package](unity.md) instead; it contains the same
library.

## 1. Build a system

A system has input variables, output variables and rules. Each variable has a range and named terms; a term's
membership function gives the degree, from 0 to 1, to which a value belongs to it.

```csharp
using Lotfi;

FuzzySystem tipper = FuzzySystem.Mamdani()
    .Named("tipper")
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

Console.WriteLine(tipper);
```

```text
Mamdani system 'tipper': inputs service, food; outputs tip; 3 rule(s)
```

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/tipper-variables-dark.svg">
  <img alt="Three panels: service with Gaussian terms poor, good and excellent; food with trapezoidal terms rancid and delicious; tip with triangular terms cheap, average and generous." src="images/tipper-variables-light.svg">
</picture>

The variables this code defines; each term has the colour of the rule it appears in.

- `FuzzySystem.Mamdani()` starts with the Mamdani defaults: `and` = Minimum, `or` = Maximum, implication Minimum,
  aggregation Maximum, `Centroid` with automatic (here exact) integration. `Sugeno()` and `Tsukamoto()` start the
  other [kinds](inference.md).
- Term methods take FuzzyLite's parameter order and an optional `height`; see
  [Membership functions](membership-functions.md).
- `Rules` takes one rule per line and ignores blank lines and `#` / `//` comments. The
  [rule language](rule-language.md) has `and`, `or`, parentheses, hedges (`very`, `not`, …) and weights (`with 0.5`).
- Each builder call checks its own arguments: an invalid term throws at once, naming the variable and the term.
  `Build()` checks the rest (for example that rules name existing variables and terms) and compiles an immutable,
  thread-safe `FuzzySystem`. Errors are `FuzzyDefinitionException`s ([Diagnostics](diagnostics.md)).

## 2. Evaluate

```csharp
FuzzyResult result = tipper.Evaluate(("service", 3.0), ("food", 8.0));   // by name
Console.WriteLine(result["tip"]);                                         // by output name
Console.WriteLine(result.Value);                                          // the only output
Console.WriteLine(tipper.Evaluate(3.0, 8.0).Value);                       // by position, in declared order
foreach (var (name, value) in result)
{
    Console.WriteLine($"{name} = {value:F3}");
}
```

```text
18.005890519277806
18.005890519277806
18.005890519277806
tip = 18.006
```

These overloads allocate a small result; the span overloads allocate nothing ([Performance](performance.md)).

- Inputs outside a variable's range are clamped by default; `OutOfRange(OutOfRangePolicy.Allow)` or `.Throw` change
  that.
- A NaN input makes every output NaN.
- When no rule fires, an output returns its default: the middle of its range unless set with `Default(value)`.

[Inference](inference.md) has the full rules.

## 3. Explain a result

```csharp
Explanation why = tipper.Explain(("service", 3.0), ("food", 8.0));
Console.WriteLine(why);
```

```text
Inputs
  service = 3
    poor       0.135335
    good       0.411112
    excellent  0.000019
  food = 8
    rancid     0
    delicious  0.5
Rules
  1. activation 0.135335  if service is poor or food is rancid then tip is cheap
  2. activation 0.411112  if service is good then tip is average
  3. activation 0.5       if service is excellent or food is delicious then tip is generous
Outputs
  tip = 18.005891
    cheap     0.135335
    average   0.411112
    generous  0.5
    aggregated set: 10 breakpoints, area 8.277831
```

Every number is also available as data (`why.Rules[1].Activation`, `why.Outputs[0].AggregatedSet`, …); see
[Diagnostics](diagnostics.md).

## 4. Load and save models

```csharp
using Lotfi;

FuzzySystem brain = FuzzySystem.Load("npc-brain.fll");   // the NPC sample's brain; format from the extension
Console.WriteLine(brain);
Console.WriteLine($"{brain.Evaluate(("health", 40.0), ("distance", 3.0), ("threat", 80.0))["aggression"]:F3}");
```

```text
Mamdani system 'npc_brain': inputs health, distance, threat; outputs aggression, urgency; 13 rule(s)
17.068
```

`FromFll(text)`, `FromFis(text)`, `ToFll()`, `ToFis()` and `Save(path)` work with strings and files. An imported model
reproduces the numbers of the tool that wrote it; pass `Integration = Integration.Auto` in the read options to
defuzzify exactly. See [File formats](file-formats.md).

## 5. Change a system

A `FuzzySystem` never changes. `ToBuilder()` returns an editable copy:

```csharp
FuzzySystem stingy = tipper.ToBuilder()
    .Output("tip", v => v.RemoveTerm("generous").Triangle("generous", 15, 20, 25))
    .Build();
Console.WriteLine($"{stingy.Evaluate(3.0, 8.0).Value:F3}");
```

```text
15.439
```

## Next

- [Concepts](concepts.md): what `Evaluate` does, step by step.
- [Typed rules](rule-language.md#typed-rules): the same rules built in code, without strings.
- [Defuzzification](defuzzification.md): why the result is exact, and when it is not.
- [`samples/Tipper`](../samples/Tipper/Program.cs) is this page as a program;
  [`samples/NpcBrain`](../samples/NpcBrain/README.md) runs the Unity sample's NPC brain in the console.
