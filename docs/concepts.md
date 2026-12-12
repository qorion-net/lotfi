# Concepts

This page follows one evaluation of the [tipper](getting-started.md) (service 3, food 8). The numbers come from
`Explain`.

## Fuzzy sets

A fuzzy set gives every value a membership degree between 0 and 1. A service rating of 3 is `poor` to degree 0.135,
`good` to 0.411 and `excellent` to 0.000019. The function that assigns the degrees is a membership function;
[there are 18 shapes](membership-functions.md), plus your own.

```csharp
var service = tipper.Inputs["service"];
foreach (var term in service.Terms)
{
    Console.WriteLine($"{term.Name,-10} {term.Membership(3.0):F6}");
}
```

```text
poor       0.135335
good       0.411112
excellent  0.000019
```

## Linguistic variables

A linguistic variable (service, food, tip) has a range and named fuzzy sets, its terms. Terms usually overlap, so a
value can be partly one term and partly another; the overlap makes the output change smoothly.

## Rules

```text
if service is excellent or food is delicious then tip is generous
```

- The **antecedent** (between `if` and `then`) combines propositions such as `service is excellent` with `and` and
  `or`, optionally modified by **hedges** (`very`, `somewhat`, `not`, …).
- The **consequent** (after `then`) names an output term.
- A **weight** (`with 0.5`) scales the rule's strength.

Grammar: [Rule language](rule-language.md).

## Inference

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/inference-dark.svg">
  <img alt="Three panels for service 3 and food 8. a: the inputs meet their terms at the degrees 0.135, 0.411 and 0.500. b: the three output terms clipped at those activations. c: the aggregated set with its centroid at 18.006." src="images/inference-light.svg">
</picture>

**a** fuzzification, **b** each rule clips its output term (thin lines: unclipped), **c** the aggregated set and its
centroid; colours identify the rules.

1. **Fuzzify.** Each input becomes degrees of its terms: service is poor 0.135, good 0.411, excellent 0.000019; food
   is rancid 0, delicious 0.5.
2. **Evaluate the antecedents.** `and` is a T-norm (default Minimum), `or` an S-norm (default Maximum). Rule 1 fires at
   max(0.135, 0) = 0.135, rule 2 at 0.411, rule 3 at max(0.000019, 0.5) = 0.5. A rule's **activation** is this degree
   times its weight.
3. **Imply.** Each rule shapes its consequent term with its activation. Minimum implication clips it: `cheap` becomes a
   trapezoid of height 0.135, `average` 0.411, `generous` 0.5.
4. **Aggregate.** An S-norm (default Maximum) combines the implied sets of an output into one **aggregated set**: here
   the upper envelope of the three clipped triangles.
5. **Defuzzify.** A defuzzifier reduces the aggregated set to one number. The centroid (the x of the centre of area)
   is 18.006. Lotfi computes it exactly from the set's breakpoints; see [Defuzzification](defuzzification.md).

This is Mamdani inference. The other two kinds replace steps 3 to 5:

- **Takagi–Sugeno**: consequents are constants or linear functions of the inputs; the output is their
  activation-weighted average (or sum).
- **Tsukamoto**: consequents are monotonic sets; each rule contributes the point where its set reaches the rule's
  activation, and the points are averaged with the activations as weights.

Exact semantics, defaults, NaN and out-of-range inputs: [Inference](inference.md).

## The result is a function

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/response-surface-dark.svg">
  <img alt="Filled contour plot of the tip over service (horizontal, 0 to 10) and food (vertical, 0 to 10) with contour lines at 8, 12, 16, 20 and 24 percent: low in the lower left, high along the right edge; service 3, food 8 is marked at 18.006." src="images/response-surface-light.svg">
</picture>

The tip over all inputs (101 × 101 grid, 5.1 to 24.9 %); the circle marks service 3, food 8.

## Vocabulary

| Term | Meaning | In Lotfi |
|---|---|---|
| Membership degree | How much a value belongs to a fuzzy set, 0 to 1 (higher with term heights > 1) | `Term.Membership(x)` |
| Membership function | The function giving the degrees of a term | `MembershipFunction` |
| Linguistic variable | A named quantity with a range and terms | `InputVariable`, `OutputVariable` |
| Hedge | A modifier of a degree inside a proposition | `Hedge` (`very`, `not`, …) |
| T-norm / S-norm | Fuzzy `and` / fuzzy `or` | `TNorm`, `SNorm` |
| Activation | The degree a rule fires with: antecedent degree × weight | `RuleExplanation.Activation` |
| Implication | How an activation shapes a consequent set (Mamdani) | `FuzzySystemBuilder.Implication` |
| Aggregation | How the implied sets of one output are combined | `FuzzySystemBuilder.Aggregation` |
| Defuzzifier | How a fuzzy set (or weighted consequents) becomes a number | `Defuzzifier` |
| Integration | How an integral defuzzifier reads the aggregated set: exactly or by sampling | `Integration` |

## References

- Zadeh, L. A. (1965). Fuzzy sets. *Information and Control*, 8(3), 338–353.
  <https://doi.org/10.1016/S0019-9958(65)90241-X>
- Mamdani, E. H., & Assilian, S. (1975). An experiment in linguistic synthesis with a fuzzy logic controller.
  *International Journal of Man-Machine Studies*, 7(1), 1–13. <https://doi.org/10.1016/S0020-7373(75)80002-2>
- Takagi, T., & Sugeno, M. (1985). Fuzzy identification of systems and its applications to modeling and control.
  *IEEE Transactions on Systems, Man, and Cybernetics*, SMC-15(1), 116–132.
  <https://doi.org/10.1109/TSMC.1985.6313399>
- Tsukamoto, Y. (1979). An approach to fuzzy reasoning method. In M. M. Gupta, R. K. Ragade & R. R. Yager (Eds.),
  *Advances in Fuzzy Set Theory and Applications*. North-Holland.
- Rada-Vilela, J. (2018). *The FuzzyLite Libraries for Fuzzy Logic Control*. <https://fuzzylite.com>
