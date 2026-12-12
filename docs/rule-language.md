# Rule language

Rules are plain text, one per line. The [typed API](#typed-rules) builds the same rules in code, with identical
semantics.

```text
if temperature is hot and humidity is not humid then fan is full with 0.8
```

## Grammar

```text
rule        := 'if' antecedent 'then' consequent ('and' consequent)* ('with' number)?
antecedent  := or_expr
or_expr     := and_expr ('or' and_expr)*
and_expr    := primary ('and' primary)*
primary     := '(' or_expr ')' | proposition
proposition := identifier 'is' hedge* identifier
consequent  := identifier 'is' identifier
identifier  := (letter | '_') (letter | digit | '_')*
```

- **Precedence**: `and` binds tighter than `or`; `a or b and c` is `a or (b and c)`. Use parentheses to group
  otherwise.
- **Chains** fold from the left: `a and b and c` is `and(and(a, b), c)`. This matters only for custom operators that
  are not associative.
- **Hedges** apply right to left: `not very hot` is `not(very(hot))`. Consequents take no hedges.
- **Weights**: `with w` multiplies the rule's activation; w is in [0, 1] (default 1).
- **Several consequents**: `then tip is high and mood is good` concludes on several outputs.
- **Case**: keywords (`if then is and or with`) are case-insensitive; variable, term and hedge names are
  case-sensitive.
- **Identifiers** may use any Unicode letters and digits: `if obsługa is wyśmienita then napiwek is hojny` is valid.
- **Reserved words**: keywords and hedge names (built-in and registered) cannot name variables or terms, in any case.
- **Comments**: `#` and `//` start a comment anywhere on a line. `Rules(text)` takes one rule per line and skips blank
  lines; `Rule(text)` takes exactly one rule, which may span lines.

`Rule`/`Rules` parse immediately, so a syntax error throws at that call. `Build()` resolves names, so variables,
terms and hedges may be declared in any order.

## Example

```csharp
using Lotfi;

var climate = FuzzySystem.Mamdani()
    .Input("temperature", 0, 40, v => v
        .Ramp("cold", 15, 5).Triangle("comfortable", 15, 21, 27).Ramp("hot", 25, 35))
    .Input("humidity", 0, 100, v => v
        .Ramp("dry", 40, 20).Ramp("humid", 50, 80))
    .Output("fan", 0, 100, v => v
        .Triangle("off", 0, 0, 30).Triangle("medium", 20, 50, 80).Triangle("full", 70, 100, 100))
    .Rules("""
        # one rule per line; comments start with # or //
        if temperature is cold then fan is off
        if temperature is comfortable and humidity is not humid then fan is off
        if temperature is hot or temperature is comfortable and humidity is humid then fan is medium
        IF temperature IS very hot THEN fan IS full WITH 0.8   // keywords in any case
        if (temperature is hot or humidity is humid) and humidity is somewhat humid then fan is full
        """)
    .Build();

foreach (var rule in climate.Rules)
{
    Console.WriteLine(rule.Text);
}

Console.WriteLine(climate.Rules[2].Antecedent.GetType().Name);
Console.WriteLine($"{climate.Evaluate(("temperature", 31.0), ("humidity", 70.0))["fan"]:F3}");
```

```text
if temperature is cold then fan is off
if temperature is comfortable and humidity is not humid then fan is off
if temperature is hot or temperature is comfortable and humidity is humid then fan is medium
if temperature is very hot then fan is full with 0.8
if (temperature is hot or humidity is humid) and humidity is somewhat humid then fan is full
OrExpression
63.299
```

`Rule.Text` is the canonical form of a rule; it always parses back to the same rule.

## Hedges

| Hedge | Value for degree x |
|---|---|
| `not` | 1 − x |
| `very` | x² |
| `somewhat` | √x |
| `extremely` | 2x² for x ≤ 0.5, otherwise 1 − 2(1 − x)² |
| `seldom` | √(x/2) for x ≤ 0.5, otherwise 1 − √((1 − x)/2) |

The definitions are FuzzyLite's. `Hedge.Create` registers your own; its name becomes a reserved word:

```csharp
FuzzySystem withHedge = tipper.ToBuilder()
    .Hedge(Hedge.Create("rather", degree => Math.Pow(degree, 1.5)))
    .ClearRules()
    .Rules("""
        if service is rather poor then tip is cheap
        if service is good then tip is average
        if service is excellent or food is delicious then tip is generous
        """)
    .Build();
Console.WriteLine($"{withHedge.Evaluate(3.0, 8.0).Value:F3}");
```

```text
19.352
```

## Typed rules

`RuleBuilder` builds rules without strings: `Is` creates a proposition, `&` and `|` combine expressions (C# precedence
matches the rule language), hedges are methods on a proposition, and `Then` / `WithWeight` complete the rule.

```csharp
using Lotfi;
using static Lotfi.RuleBuilder;

var fan = FuzzySystem.Mamdani()
    .Input("temperature", 0, 40, v => v.Ramp("cold", 15, 5).Ramp("hot", 25, 35))
    .Input("humidity", 0, 100, v => v.Ramp("dry", 40, 20).Ramp("humid", 50, 80))
    .Output("fan", 0, 100, v => v.Triangle("off", 0, 0, 50).Triangle("full", 50, 100, 100))
    .Rule(When(Is("temperature", "cold") | Is("humidity", "dry")).Then("fan", "off"))
    .Rule(When(Is("temperature", "hot").Very() & Is("humidity", "humid").Not()).Then("fan", "full").WithWeight(0.8))
    .Rule(When(Is("temperature", "hot") & (Is("humidity", "humid") | Is("humidity", "dry").Not())).Then("fan", "full"))
    .Build();

foreach (var rule in fan.Rules)
{
    Console.WriteLine(rule.Text);
}
```

```text
if temperature is cold or humidity is dry then fan is off
if temperature is very hot and humidity is not humid then fan is full with 0.8
if temperature is hot and (humidity is humid or humidity is not dry) then fan is full
```

- `.Not()`, `.Very()`, `.Somewhat()`, `.Extremely()`, `.Seldom()` and `.With(hedge)` wrap the proposition:
  `Is("t", "hot").Very().Not()` reads `t is not very hot`.
- Custom hedges used by typed rules are registered automatically.
- `Rule.When(...)` is the same entry point without `using static`.
- Parsed and typed rules share one public expression tree, `Proposition` (`VariableName`, `TermName`, `Hedges`),
  `AndExpression` and `OrExpression` (`Left`, `Right`), so tools can inspect `FuzzySystem.Rules[i].Antecedent`.

## Errors

Text rules report the rule number, the line and column in the text you passed, the rule with a caret under the
problem, and a suggestion for misspelt names (edit distance with transpositions):

```text
Rule 1, column 4: unknown input variable 'servce'. Did you mean 'service'?
    if servce is poor then tip is cheap
       ^^^^^^
```

```text
Rule 1, column 15: unknown hedge 'realy'.
    if service is realy poor then tip is cheap
                  ^^^^^
```

They are `RuleSyntaxException`s (a `FuzzyDefinitionException`) with `Line`, `Column`, `RuleText` and `Suggestion`.
Typed rules have no text position, so their errors name the rule instead. More messages, and how to catch them:
[Diagnostics](diagnostics.md#messages).

## Limits

- Parentheses nest at most `Expression.MaxNesting` = 64 levels; the 65th `(` throws
  `parentheses are nested more than 64 levels deep` (`.fll` readers report it as a `FuzzyFormatException` on the
  rule's line). Typed expressions enforce the same cap on the parentheses their text needs, so every `Rule.Text`
  parses back.
- Chains of any length work: nothing recurses in proportion to a rule's length. The tests parse, compile, evaluate and
  round-trip through `.fll` rules of 100,000 propositions on a default stack, and through `.fis` (one proposition per
  input) a rule over 3,000 inputs.
- An empty or comment-only `Rule(text)` throws (`the rule is empty …`); a weight outside [0, 1] throws; a weight of −0
  is stored as 0.
