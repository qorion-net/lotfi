# Diagnostics

## `Explain`

`system.Explain(inputs)` evaluates like `Evaluate` and returns an `Explanation` with every intermediate value. It
allocates: use it for tools, inspectors, logs and tests, not in a hot loop. `ToString()` renders the report shown in
[Getting started](getting-started.md#3-explain-a-result); the values are also available as data:

| Member | Contents |
|---|---|
| `Inputs[i]` (`InputExplanation`) | `Variable`, `RawValue` (as given), `Value` (after the out-of-range policy), `Degrees` (every term's membership) |
| `Rules[i]` (`RuleExplanation`) | `Rule`, `Number` (1-based), `AntecedentDegree`, `Weight`, `Activation` |
| `Outputs[i]` (`OutputExplanation`) | `Variable`, `Value`, `IsDefault`, `Activations` (per term: the aggregation of the activations of the rules concluding it), `AggregatedSet` (Mamdani) |
| `Result` | the crisp outputs, identical to `Evaluate` |

`AggregatedSet` is a `PiecewiseLinear`: the exact aggregated set, or for a sampled output the polygon through its
samples. Plot it or recompute statistics (`Area()`, `Centroid()`, `Bisector()`, `MaximaMean()`, …). It is `null` for
Sugeno and Tsukamoto outputs.

```csharp
Explanation why = tipper.Explain(("service", 12.0), ("food", 8.0));   // 12 is outside 0..10

InputExplanation service = why.Inputs[0];
Console.WriteLine($"service: given {service.RawValue}, used {service.Value}");

foreach (RuleExplanation rule in why.Rules)
{
    Console.WriteLine($"rule {rule.Number}: {rule.Activation:F3}  {rule.Rule.Text}");
}

OutputExplanation tip = why.Outputs[0];
Console.WriteLine($"tip {tip.Value:F3} (default: {tip.IsDefault}), set of {tip.AggregatedSet!.Count} breakpoints");
```

```text
service: given 12, used 10
rule 1: 0.000  if service is poor or food is rancid then tip is cheap
rule 2: 0.004  if service is good then tip is average
rule 3: 1.000  if service is excellent or food is delicious then tip is generous
tip 24.923 (default: False), set of 9 breakpoints
```

- When no rule fires, `IsDefault` is true and the report says so.
- When an input is NaN, every degree, activation and output is NaN, and the inputs are reported as given.

## Exceptions

| Exception | Thrown by | Means |
|---|---|---|
| `FuzzyDefinitionException` | builder calls, `Build()` | the model is invalid; the message names the variable, term or rule |
| `RuleSyntaxException` (a `FuzzyDefinitionException`) | `Rule(text)`, `Rules(text)`, `Build()` | a text rule cannot be parsed or refers to an unknown name; has `Line`, `Column`, `RuleText`, `Suggestion` |
| `FuzzyFormatException` | `FromFll`, `FromFis`, `Load`, `ToFll`, `ToFis`, `Save` | a file is invalid or uses an unsupported feature (has `Line`), or a system cannot be written in a format |
| `ArgumentException` and subclasses | `Evaluate`, `Explain`, constructors | a bad call: an unknown or missing input name, a wrong span length, an input out of range under `OutOfRangePolicy.Throw` |

- The three Lotfi exceptions derive from `FuzzyException`.
- Problems local to one call (a name, a range, a term's parameters, a duplicate name, rule syntax) are reported by that
  call; everything that needs the whole model (rule references, kinds, defuzzifiers, exact integrability) by
  `Build()`.
- Unknown names get a "did you mean" suggestion when a known name is close (edit distance with transpositions, up to a
  third of the name's length).

## Messages

Common mistakes and what Lotfi says:

```csharp
using Lotfi;
using static Lotfi.RuleBuilder;

FuzzySystemBuilder Tipper() => FuzzySystem.Mamdani()
    .Input("service", 0, 10, v => v
        .Gaussian("poor", 0, 1.5).Gaussian("good", 5, 1.5).Gaussian("excellent", 10, 1.5))
    .Input("food", 0, 10, v => v
        .Trapezoid("rancid", 0, 0, 1, 3).Trapezoid("delicious", 7, 9, 10, 10))
    .Output("tip", 0, 30, v => v
        .Triangle("cheap", 0, 5, 10).Triangle("average", 10, 15, 20).Triangle("generous", 20, 25, 30));

void Show(Action action)
{
    try
    {
        action();
    }
    catch (Exception exception)
    {
        Console.WriteLine($"{exception.GetType().Name}: {exception.Message}");
        Console.WriteLine();
    }
}

Show(() => Tipper().Rules("""
    if service is poor or food is rancid then tip is cheap
    if service is excelent then tip is generous
    """).Build());
Show(() => Tipper().Rule("if service is poor tip is cheap"));
Show(() => Tipper().Rule(When(Is("service", "excelent")).Then("tip", "generous")).Build());
Show(() => FuzzySystem.Mamdani().Input("x", 0, 1, v => v.Triangle("a", 0.5, 0.2, 1)));
Show(() => FuzzySystem.Mamdani().Input("x", 1, 0, v => v.Ramp("a", 0, 1)));
Show(() => Tipper().Build());

FuzzySystem tipper = Tipper().Rule("if service is good then tip is average").Build();
Show(() => tipper.Evaluate(("servic", 3.0), ("food", 8.0)));
Show(() => tipper.Evaluate(("service", 3.0)));
Show(() => tipper.Evaluate(3.0));
```

```text
RuleSyntaxException: Rule 2, column 15: unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?
    if service is excelent then tip is generous
                  ^^^^^^^^

RuleSyntaxException: Rule 1, column 20: expected 'and', 'or' or 'then', but found 'tip'.
    if service is poor tip is cheap
                       ^^^

FuzzyDefinitionException: Rule 1 ('if service is excelent then tip is generous'): unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?

FuzzyDefinitionException: Input 'x', term 'a': Triangle requires a ≤ b ≤ c with a finite top vertex b, but got a = 0.5, b = 0.2, c = 1.

FuzzyDefinitionException: Input 'x': the range must be finite with min < max, but is [1, 0].

FuzzyDefinitionException: The system has no rules; add them with Rule(...) or Rules(...).

ArgumentException: Unknown input 'servic'. Did you mean 'service'? (Parameter 'inputs')

ArgumentException: Missing value for input(s) 'food'; every input needs a value. (Parameter 'inputs')

ArgumentException: Expected 2 input value(s) in declared order (service, food), but got 1. (Parameter 'inputs')
```

More: [rule errors](rule-language.md#errors), [file errors](file-formats.md#errors).
