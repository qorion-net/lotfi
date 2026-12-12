# File formats

| Format | Systems | Reference |
|---|---|---|
| `.fll`, FuzzyLite Language (FuzzyLite 6 syntax) | Mamdani, Sugeno, Tsukamoto | Lotfi follows FuzzyLite's term, operator and hedge definitions |
| `.fis`, MATLAB Fuzzy Logic Toolbox | Mamdani, Sugeno | Verified against MATLAB R2026b Update 1 with Fuzzy Logic Toolbox 26.2 (files written by either side) and GNU Octave's fuzzy-logic-toolkit 0.6.2 |

The C++ runtime of the Unreal plugin reads `.fll` only.

```csharp
FuzzySystem a = FuzzySystem.FromFll(fllText);           // also FllFormat.Read(text, options)
FuzzySystem b = FuzzySystem.FromFis(fisText);           // also FisFormat.Read(text, options)
FuzzySystem c = FuzzySystem.Load("tipper.fll");         // format chosen by the extension (.fll or .fis)
string fll = system.ToFll();                            // also FllFormat.Write(system, options)
string fis = system.ToFis();                            // also FisFormat.Write(system, options)
system.Save("tipper.fis");
```

## Fidelity

An imported model reproduces the numbers of the tool that wrote it. Exact defuzzification is a read option.

| Setting | `.fll` read | `.fis` read | Built in code |
|---|---|---|---|
| Integral defuzzifier | `Centroid n` → `Midpoint(n)`; no n → `Midpoint(1000)` (`FllReadOptions.DefaultResolution`) | `Riemann(101)` | `Auto` |
| Inputs outside the range | `lock-range: true` → `Clamp`, otherwise `Allow` | `Allow` (MATLAB evaluates the terms at the given value) | `Clamp` |
| Output when no rule fires | `default:` (NaN when missing) | middle of the range | middle of the range |
| Output clamping | `lock-range: true` → `ClampToRange` | off | off |
| System kind | inferred: integral defuzzifier → Mamdani; weighted with `Constant`/`Linear` → Sugeno; weighted with monotonic terms → Tsukamoto | `Type=` | chosen |

`FllReadOptions.Integration` / `FisReadOptions.Integration` replace the integration of every integral defuzzifier,
for example with `Integration.Auto` for exact results:

```csharp
using Lotfi;
using Lotfi.IO;

const string fll = """
    Engine: heater
    InputVariable: temperature
      range: 0 30
      lock-range: true
      term: cold Ramp 15 5
      term: warm Ramp 15 25
    OutputVariable: power
      range: 0 100
      lock-range: true
      aggregation: Maximum
      defuzzifier: Centroid 100
      default: 0
      term: low Triangle 0 0 50
      term: high Triangle 50 100 100
    RuleBlock: rules
      conjunction: Minimum
      disjunction: Maximum
      implication: Minimum
      activation: General
      rule: if temperature is cold then power is high
      rule: if temperature is warm then power is low
    """;

FuzzySystem asFuzzyLite = FuzzySystem.FromFll(fll);
FuzzySystem exact = FuzzySystem.FromFll(fll, new FllReadOptions { Integration = Integration.Auto });

Console.WriteLine($"{asFuzzyLite.Outputs["power"].Defuzzifier}: {asFuzzyLite.Evaluate(12.0).Value:F6}");
Console.WriteLine($"{exact.Outputs["power"].Defuzzifier}: {exact.Evaluate(12.0).Value:F6}");
```

```text
Centroid (Midpoint(100)): 78.527451
Centroid (Auto): 78.529412
```

## `.fll`

**Read**

- FuzzyLite 6 syntax; FuzzyLite 5 keys are accepted (`accumulation`, a T-norm in `activation`, `lock-valid`).
- All 20 FuzzyLite term types of [Membership functions](membership-functions.md) (every shape plus `Constant` and
  `Linear`), every built-in operator and hedge, rule weights.
- `description:` lines are ignored. Several rule blocks are merged when the operators their rules use agree; disabled
  rule blocks are skipped.
- Keys, term types and operator names match in any case; variable and term names are case-sensitive and may use
  Unicode letters.

**Rejected** with a `FuzzyFormatException` naming the line, because Lotfi cannot evaluate them as FuzzyLite would
(never silently changed):

| Construct | Why |
|---|---|
| `activation:` other than `General` (e.g. `First`, `Highest`, `Threshold`) | Lotfi evaluates every rule |
| `lock-previous: true` | Lotfi systems are stateless; use `default:` |
| `Function` terms; pyfuzzylite's `Arc` and `SemiEllipse` | formulas evaluated at run time / not FuzzyLite 6 types |
| hedges in consequents, the hedge `any` | not part of Lotfi's rule semantics |
| `enabled: false` on a variable | would change the model's meaning |
| missing Mamdani operators (`implication: none`, `aggregation: none`) | a Mamdani output needs them |
| rule weights outside [0, 1] | Lotfi limits weights to [0, 1] |
| rule blocks whose operators disagree | they cannot be merged into one system |

**Write**: FuzzyLite 6 layout (`FllWriteOptions`: `Indent`, `NewLine`) with shortest round-trip numbers. Not
writable (it would not read back): a `Custom` membership function, a custom operator or hedge, a rule that uses a term
named `any`, a system name containing `#` or a line break or with surrounding whitespace.

## `.fis`

**Read**

- `mamdani` and `sugeno` systems.
- Membership functions `trimf trapmf gaussmf gauss2mf gbellmf sigmf dsigmf psigmf zmf smf pimf linzmf linsmf constant
  linear` with MATLAB's parameter order, mapped to the FuzzyLite shapes as listed in
  [Membership functions](membership-functions.md).
- MATLAB's operator names (`min prod max probor sum`) and those written by FuzzyLite and Octave
  (`algebraic_product`, `bounded_difference`, `einstein_sum`, …).
- Numeric rule lines: 1-based term indices, `0` for "don't care", a negative index for `not`, a weight and the
  connective (1 = and, 2 = or).
- Names that are not rule-language identifiers (`'room temperature'`) are sanitised (`room_temperature`); the original
  is kept as `DisplayName` and written back.
- Files written by MATLAB's `writeFIS` (`Version=2.0`, numbers with 15 significant digits) read as they are.

**Rejected**: type-2 systems (MATLAB writes them with `Type='mamdani'` and a `TypeReductionMethod` key, and a lower
membership function after each parameter vector; the message says type-2); custom MATLAB functions (membership,
operator or defuzzification methods); negated consequents; fractional rule indices (MATLAB's hedge encoding);
non-finite parameters; `smf`, `pimf`, `linsmf`, `linzmf` with a ≥ b and `zmf` with a > b (MATLAB turns those into
steps that the FuzzyLite shapes do not reproduce).

**Write** needs a system MATLAB can express; otherwise the exception names the obstacle: Tsukamoto systems; terms
without a MATLAB counterpart (Rectangle, Cosine, Concave, Spike, Binary, Discrete, custom functions); heights other
than 1; infinite parameters; hedges other than `not`; antecedents that mix `and` and `or` or use an input twice;
outputs with different aggregations or defuzzifiers; custom operators. `Ramp` is written as `linsmf`/`linzmf`.
Operators that MATLAB has no built-in for (`BoundedDifference`, `EinsteinSum`, `HamacherProduct`, `DrasticSum`, …) are
written with the Octave toolkit's names (`bounded_difference`, …): Octave evaluates them, MATLAB's `readfis` stops
with "Unable to find … function" unless functions of those names are on its path. MATLAB's own operators are `min`,
`prod`, `max`, `probor` and `sum`.

**MATLAB.** Files written by `writeFIS` and files written by Lotfi (read by `readfis` without a warning) were evaluated
by MATLAB R2026b and give Lotfi's numbers with the `Riemann` integration ([Conformance](conformance.md)).
Two MATLAB behaviours are not reproduced: in a Sugeno system MATLAB counts a fired rule that leaves an output out
(index 0) in that output's weighted average as a 0; and a membership value can differ in the last bit (`trapmf`
multiplies by a reciprocal), which can move a smallest or largest of maxima by one sample.

```csharp
using Lotfi;

const string fis = """
    [System]
    Name='heater'
    Type='mamdani'
    NumInputs=1
    NumOutputs=1
    NumRules=2
    AndMethod='min'
    OrMethod='max'
    ImpMethod='min'
    AggMethod='max'
    DefuzzMethod='centroid'

    [Input1]
    Name='room temperature'
    Range=[0 30]
    NumMFs=2
    MF1='cold':'linzmf',[5 15]
    MF2='warm':'linsmf',[15 25]

    [Output1]
    Name='power'
    Range=[0 100]
    NumMFs=2
    MF1='low':'trimf',[0 0 50]
    MF2='high':'trimf',[50 100 100]

    [Rules]
    1, 2 (1) : 1
    2, 1 (1) : 1
    """;

FuzzySystem heater = FuzzySystem.FromFis(fis);
InputVariable room = heater.Inputs[0];
Console.WriteLine($"{room.Name} ('{room.DisplayName}')");
Console.WriteLine(heater.Rules[0].Text);
Console.WriteLine($"{heater.Outputs[0].Defuzzifier}: {heater.Evaluate(12.0).Value:F6}");
```

```text
room_temperature ('room temperature')
if room_temperature is cold then power is high
Centroid (Riemann(101)): 78.782946
```

## Directives

The writers keep settings a format cannot store as comment lines starting with `lotfi:`. Other tools see a comment;
Lotfi's readers apply it.

| Directive | Section | `.fll` (`#`) | `.fis` (`%`) | Written when |
|---|---|:---:|:---:|---|
| `lotfi: integration Auto` \| `Exact` \| `Midpoint n` \| `Riemann n` \| `Trapezoid n` | output | yes | yes | `.fll`: the integration is not `Midpoint`; `.fis`: it is not `Riemann(101)` |
| `lotfi: out-of-range Clamp` \| `Allow` \| `Throw` | input | yes | yes | `.fll`: `Throw`; `.fis`: not `Allow` |
| `lotfi: default <number or nan>` | output | — | yes | the default is not the middle of the range |
| `lotfi: clamp-to-range true` \| `false` | output | — | yes | the output is clamped |

A directive in the file overrides the tool's default; a read option (`Integration = …`) overrides both. The NPC brain
of the Unity sample has `# lotfi: integration Auto` in each output section, so `FuzzySystem.Load` defuzzifies it
exactly while FuzzyLite still reads the file. Writing the exact heater:

```csharp
using Lotfi;
using Lotfi.IO;

FuzzySystem heater = FuzzySystem.Mamdani()
    .Named("heater")
    .Input("temperature", 0, 30, v => v.Ramp("cold", 15, 5).Ramp("warm", 15, 25))
    .Output("power", 0, 100, v => v.Triangle("low", 0, 0, 50).Triangle("high", 50, 100, 100).Default(0))
    .Rules("""
        if temperature is cold then power is high
        if temperature is warm then power is low
        """)
    .Build();

Console.Write(heater.ToFll());
```

```text
Engine: heater
InputVariable: temperature
  enabled: true
  range: 0 30
  lock-range: true
  term: cold Ramp 15 5
  term: warm Ramp 15 25
OutputVariable: power
  enabled: true
  range: 0 100
  lock-range: false
  aggregation: Maximum
  # lotfi: integration Auto
  defuzzifier: Centroid 1000
  default: 0
  lock-previous: false
  term: low Triangle 0 0 50
  term: high Triangle 50 100 100
RuleBlock: mamdani
  enabled: true
  conjunction: Minimum
  disjunction: Maximum
  implication: Minimum
  activation: General
  rule: if temperature is cold then power is high
  rule: if temperature is warm then power is low
```

FuzzyLite reads `Centroid 1000`; Lotfi reads the directive and integrates exactly. The input gets
`lock-range: true` because the builder's default policy is `Clamp`.

## Round trips

- Numbers are written in the shortest form that parses back to the same bits (`"R"`, or `"G17"` on runtimes where
  `"R"` does not guarantee that), with the invariant culture.
- `Read(Write(system))` evaluates identically to `system`, with one exception: a `.fis` rule stores one term index per
  input, not the order of its propositions, so they read back in input order. For operators that are not idempotent
  (for example `AlgebraicProduct` over three or more propositions) the changed order can change the result in the
  last few ulp. Rules whose propositions are in input order round-trip bit for bit.
- The test suite checks these guarantees on every conformance model.

## Errors

Every problem in a file is a `FuzzyFormatException`; its message starts with the line, and `Line` holds it:

```csharp
using Lotfi;

try
{
    FuzzySystem.FromFll("""
        Engine: broken
        InputVariable: x
          range: 0 1
          term: low Function 1 - x
        """);
}
catch (FuzzyFormatException exception)
{
    Console.WriteLine(exception.Line);
    Console.WriteLine(exception.Message);
}
```

```text
4
Line 4: term 'low': Function terms (formulas evaluated at run time) are not supported.
```

- Declared counts (`NumInputs`, `NumMFs`, `NumRules`, …) never size an allocation, and sampled resolutions are limited
  to [2, 1,000,000], so a small malicious file cannot force a huge allocation.
- `FuzzySystem.Load`/`Save` let the file system's exceptions through (`FileNotFoundException`,
  `DirectoryNotFoundException`, `UnauthorizedAccessException`, …).
