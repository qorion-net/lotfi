# Lotfi conformance report

<!-- Generated from an actual run; do not edit by hand. Regenerate from the repository root with: -->
<!-- dotnet run --project conformance/generators/Lotfi.GoldenGen -c Release -- report -->

Run on 2026-12-11 (UTC) with Lotfi 0.1.0, .NET 10.0.12, Microsoft Windows 10.0.26200 (X64).
Command: `dotnet run --project conformance/generators/Lotfi.GoldenGen -c Release -- report`. Golden files: `conformance/golden/*.json` (182 suites); reviewed exclusions: `conformance/deviations.json` (22 entries). The `.fis` references are MATLAB Fuzzy Logic Toolbox 26.2 on MATLAB R2026b Update 1 (68 suites) and Octave fuzzy-logic-toolkit (MATLAB-compatible API) 0.6.2 on GNU Octave 11.3.0 (22 suites).

How to read it: *compatibility mode* replays each tool's golden file with the integration that reproduces that tool (FuzzyLite midpoint, MATLAB and Octave Riemann, scikit-fuzzy trapezoid; `compare: exact` suites with Lotfi's exact mode) and reports the largest |Δ| between Lotfi and the tool over the compared values. *Distance from exact* evaluates the same cases with `Integration.Exact` (exactly integrable Mamdani models only) and reports how far the tool's own numbers are from the exact result, i.e. the tool's discretisation error.

## Summary

<!-- conformance-summary:begin -->
| Reference | Version | Suites (passing) | Cases | Values compared | Values excluded | Max \|Δ\| vs tool, compatibility mode | Tool vs Lotfi exact, centroid: max / mean \|Δ\| | Tool vs Lotfi exact, all defuzzifiers: max / mean \|Δ\| |
|---|---|---|---|---|---|---|---|---|
| pyfuzzylite (FuzzyLite) | 8.0.6 | 39 (39) | 5582 | 35281 | 12 | 7.5e-13 | 6.4e-03 / 1.1e-04 | 2.4e+00 / 2.2e-02 |
| scikit-fuzzy | 0.5.0 | 15 (15) | 2003 | 3730 | 13 | 4.2e-13 | 7.2e-02 / 1.0e-03 | 8.3e-02 / 3.1e-03 |
| MATLAB Fuzzy Logic Toolbox | 26.2 on MATLAB R2026b Update 1 | 68 (68) | 10011 | 19904 | 238 | 6.8e-13 | 7.6e+00 / 3.2e-01 | 3.8e+01 / 1.2e+00 |
| Octave fuzzy-logic-toolkit (MATLAB-compatible API) | 0.6.2 on GNU Octave 11.3.0 | 22 (22) | 3039 | 4827 | 186 | 1.4e-14 | 3.8e-02 / 3.7e-03 | 1.9e+00 / 4.0e-02 |
| Lotfi C# reference (`lotfi-*`, pins the C++ port) | 0.1.0 | 38 (38) | 5784 | 37029 | 0 | 0 | n/a | n/a |
<!-- conformance-summary:end -->

Values are case × output pairs. *Excluded* values are selected by the reviewed deviation list below (they are still evaluated, and counted). Distances are absolute, in output units (the output ranges are 1 to 1600 units wide). scikit-fuzzy's four `skfuzzy.control` suites (`compare: exact`) are replayed against Lotfi's exact mode with the tolerances derived from their measured deviation (10⁻⁵ to 0.2), so they count towards the distance from exact, not towards the compatibility mode. The `lotfi` row replays Lotfi's own golden files (exact / automatic integration), which pin the C++ port; it has no distance from exact by construction.

## Distance of each reference tool from Lotfi's exact result

Per tool, sampling scheme, number of points and defuzzifier, over the exactly integrable Mamdani suites (values where the output default applies, where the reference has no value, where the bisector is not unique, or that the deviation list excludes are left out). Centroids are continuous in the aggregated set; bisector and maxima are sample positions and jump near zero-membership gaps and near-equal maxima, which is where the large maxima come from. MATLAB's smallest and largest of maxima take the sample with the smallest or largest absolute x, so on ranges with negative values their distance also measures that definition (Lotfi's exact mode takes the smallest or largest x).

| Tool | Scheme | Points | Defuzzifier | Suites | Values | Max \|tool − exact\| | Mean \|tool − exact\| |
|---|---|---|---|---|---|---|---|
| pyfuzzylite (FuzzyLite) | midpoint | 100 | Centroid | 1 | 137 | 6.4e-03 | 8.4e-04 |
| pyfuzzylite (FuzzyLite) | midpoint | 100 | Bisector | 1 | 132 | 2.4e+00 | 1.4e-01 |
| pyfuzzylite (FuzzyLite) | midpoint | 100 | MeanOfMaxima | 1 | 137 | 1.8e-15 | 6.5e-17 |
| pyfuzzylite (FuzzyLite) | midpoint | 100 | SmallestOfMaxima | 1 | 137 | 2.3e-01 | 1.3e-01 |
| pyfuzzylite (FuzzyLite) | midpoint | 100 | LargestOfMaxima | 1 | 137 | 2.3e-01 | 1.3e-01 |
| pyfuzzylite (FuzzyLite) | midpoint | 1000 | Centroid | 1 | 137 | 8.6e-05 | 9.3e-06 |
| pyfuzzylite (FuzzyLite) | midpoint | 1000 | Bisector | 1 | 132 | 2.5e-02 | 1.4e-02 |
| pyfuzzylite (FuzzyLite) | midpoint | 1000 | MeanOfMaxima | 1 | 137 | 1.2e-02 | 7.6e-03 |
| pyfuzzylite (FuzzyLite) | midpoint | 1000 | SmallestOfMaxima | 1 | 137 | 2.5e-02 | 1.3e-02 |
| pyfuzzylite (FuzzyLite) | midpoint | 1000 | LargestOfMaxima | 1 | 137 | 2.4e-02 | 1.3e-02 |
| pyfuzzylite (FuzzyLite) | midpoint | 300 | Centroid | 1 | 280 | 1.4e-14 | 4.5e-15 |
| pyfuzzylite (FuzzyLite) | midpoint | 400/300/200 | Centroid | 1 | 134 | 2.7e-05 | 9.1e-07 |
| pyfuzzylite (FuzzyLite) | midpoint | 400/300/200 | Bisector | 1 | 133 | 3.3e-03 | 2.0e-03 |
| pyfuzzylite (FuzzyLite) | midpoint | 400/300/200 | LargestOfMaxima | 1 | 151 | 2.5e-03 | 2.5e-03 |
| pyfuzzylite (FuzzyLite) | midpoint | 500 | Centroid | 6 | 752 | 1.4e-03 | 4.8e-05 |
| scikit-fuzzy | skfuzzy.control (upsampled) | 2501 | Centroid | 2 | 250 | 1.6e-05 | 9.6e-07 |
| scikit-fuzzy | skfuzzy.control (upsampled) | 2501 | Bisector | 1 | 122 | 6.1e-06 | 6.4e-07 |
| scikit-fuzzy | skfuzzy.control (upsampled) | 51 | Centroid | 1 | 125 | 7.2e-02 | 8.2e-03 |
| scikit-fuzzy | trapezoid | 1001 | Centroid | 1 | 137 | 9.3e-05 | 1.6e-05 |
| scikit-fuzzy | trapezoid | 1001 | Bisector | 1 | 132 | 9.3e-05 | 1.0e-05 |
| scikit-fuzzy | trapezoid | 301 | Centroid | 3 | 411 | 1.2e-03 | 1.4e-04 |
| scikit-fuzzy | trapezoid | 301 | Bisector | 1 | 132 | 6.9e-04 | 8.7e-05 |
| scikit-fuzzy | trapezoid | 301 | MeanOfMaxima | 1 | 137 | 4.2e-02 | 3.6e-03 |
| scikit-fuzzy | trapezoid | 301 | SmallestOfMaxima | 1 | 137 | 8.3e-02 | 1.9e-02 |
| scikit-fuzzy | trapezoid | 301 | LargestOfMaxima | 1 | 137 | 7.9e-02 | 1.1e-02 |
| scikit-fuzzy | trapezoid | 501 | Centroid | 1 | 123 | 6.6e-04 | 7.6e-05 |
| MATLAB Fuzzy Logic Toolbox | riemann | 1001 | Centroid | 3 | 396 | 5.9e-02 | 7.9e-03 |
| MATLAB Fuzzy Logic Toolbox | riemann | 1001 | Bisector | 2 | 668 | 1.7e+00 | 1.6e-01 |
| MATLAB Fuzzy Logic Toolbox | riemann | 1001 | MeanOfMaxima | 1 | 155 | 3.3e-02 | 1.8e-03 |
| MATLAB Fuzzy Logic Toolbox | riemann | 1001 | SmallestOfMaxima | 1 | 154 | 1.0e-01 | 5.2e-03 |
| MATLAB Fuzzy Logic Toolbox | riemann | 1001 | LargestOfMaxima | 1 | 154 | 8.2e-02 | 3.4e-03 |
| MATLAB Fuzzy Logic Toolbox | riemann | 101 | Centroid | 11 | 2028 | 7.6e+00 | 4.0e-01 |
| MATLAB Fuzzy Logic Toolbox | riemann | 101 | Bisector | 3 | 788 | 1.5e+01 | 8.8e-01 |
| MATLAB Fuzzy Logic Toolbox | riemann | 101 | MeanOfMaxima | 3 | 788 | 8.0e+00 | 5.0e-01 |
| MATLAB Fuzzy Logic Toolbox | riemann | 101 | SmallestOfMaxima | 3 | 787 | 2.0e+01 | 2.4e+00 |
| MATLAB Fuzzy Logic Toolbox | riemann | 101 | LargestOfMaxima | 3 | 787 | 2.9e+01 | 2.1e+00 |
| MATLAB Fuzzy Logic Toolbox | riemann | 11 | Centroid | 1 | 155 | 1.6e+00 | 5.1e-01 |
| MATLAB Fuzzy Logic Toolbox | riemann | 11 | Bisector | 2 | 274 | 1.6e+01 | 2.5e+00 |
| MATLAB Fuzzy Logic Toolbox | riemann | 11 | MeanOfMaxima | 1 | 155 | 2.0e+01 | 5.1e+00 |
| MATLAB Fuzzy Logic Toolbox | riemann | 11 | SmallestOfMaxima | 1 | 155 | 3.8e+01 | 7.9e+00 |
| MATLAB Fuzzy Logic Toolbox | riemann | 11 | LargestOfMaxima | 1 | 155 | 3.5e+01 | 5.2e+00 |
| MATLAB Fuzzy Logic Toolbox | riemann | 5001 | Centroid | 1 | 155 | 7.5e-06 | 7.6e-07 |
| Octave fuzzy-logic-toolkit (MATLAB-compatible API) | riemann | 1001 | Centroid | 1 | 151 | 2.5e-04 | 2.3e-05 |
| Octave fuzzy-logic-toolkit (MATLAB-compatible API) | riemann | 1001 | Bisector | 1 | 151 | 5.0e-02 | 2.8e-02 |
| Octave fuzzy-logic-toolkit (MATLAB-compatible API) | riemann | 1001 | MeanOfMaxima | 1 | 151 | 3.3e-02 | 1.5e-03 |
| Octave fuzzy-logic-toolkit (MATLAB-compatible API) | riemann | 101 | Centroid | 5 | 711 | 3.8e-02 | 4.4e-03 |
| Octave fuzzy-logic-toolkit (MATLAB-compatible API) | riemann | 101 | Bisector | 1 | 151 | 5.0e-01 | 3.0e-01 |
| Octave fuzzy-logic-toolkit (MATLAB-compatible API) | riemann | 101 | MeanOfMaxima | 1 | 151 | 1.9e+00 | 4.2e-02 |
| Octave fuzzy-logic-toolkit (MATLAB-compatible API) | riemann | 101 | SmallestOfMaxima | 1 | 151 | 1.0e+00 | 4.1e-02 |
| Octave fuzzy-logic-toolkit (MATLAB-compatible API) | riemann | 101 | LargestOfMaxima | 1 | 151 | 8.1e-01 | 3.6e-02 |

Mamdani suites without an exact comparison (their model is not exactly integrable): `fl-fan-ops-d` (the implication EinsteinProduct has no exact piecewise-linear form); `fl-fan-ops-e` (the aggregation AlgebraicSum has no exact piecewise-linear form); `fl-fan-ops-f` (the implication NilpotentMinimum has no exact piecewise-linear form); `fl-thermostat` (term 'off'); `matlab-fan-builtin-ops-b` (the aggregation AlgebraicSum has no exact piecewise-linear form); `matlab-fan-builtin-ops-c` (the aggregation AlgebraicSum has no exact piecewise-linear form); `matlab-fan-ops-c` (the aggregation AlgebraicSum has no exact piecewise-linear form); `matlab-reads-lotfi-lom-101` (term 'low'); `matlab-reads-lotfi-mamdani-1001` (term 'low'); `matlab-reads-lotfi-mamdani-101` (term 'low'); `matlab-reads-lotfi-mom-101` (the aggregation AlgebraicSum has no exact piecewise-linear form); `matlab-reads-lotfi-ops-bisector-101` (term 'low'); `matlab-reads-lotfi-som-101` (term 'low'); `matlab-smooth-centroid-101` (term 'o_gauss'); `matlab-written-bisector-101` (term 'part'); `matlab-written-lom-101` (the aggregation AlgebraicSum has no exact piecewise-linear form); `matlab-written-mamdani-1001` (term 'part'); `matlab-written-mamdani-101` (term 'part'); `octave-fan-ops-c` (the aggregation AlgebraicSum has no exact piecewise-linear form); `octave-smooth-centroid-101` (term 'o_gauss').

## MATLAB and the Octave toolkit, value by value

Each `matlab-*` suite named like an `octave-*` suite runs the same model on the same inputs (plus inputs outside the ranges, which Octave's `evalfis` refuses). Values are matched by input vector and compared at the suite's tolerance (the Octave bisector index is converted to x). This compares the two tools with each other; Lotfi is not involved.

| MATLAB suite | Octave suite | Shared values | Agree | Differ | Octave error | Max \|Δ\| where they agree | Max \|Δ\| where they differ |
|---|---|---|---|---|---|---|---|
| `matlab-fan-bisector-1001` | `octave-fan-bisector-1001` | 151 | 151 | 0 | 0 | 0 | – |
| `matlab-fan-bisector-101` | `octave-fan-bisector-101` | 151 | 151 | 0 | 0 | 0 | – |
| `matlab-fan-centroid-1001` | `octave-fan-centroid-1001` | 151 | 151 | 0 | 0 | 1.4e-14 | – |
| `matlab-fan-centroid-101` | `octave-fan-centroid-101` | 151 | 151 | 0 | 0 | 1.4e-14 | – |
| `matlab-fan-lom-101` | `octave-fan-lom-101` | 151 | 150 | 1 | 0 | 0 | 1.0e+00 |
| `matlab-fan-mom-1001` | `octave-fan-mom-1001` | 151 | 151 | 0 | 0 | 7.1e-15 | – |
| `matlab-fan-mom-101` | `octave-fan-mom-101` | 151 | 151 | 0 | 0 | 0 | – |
| `matlab-fan-ops-a` | `octave-fan-ops-a` | 151 | 151 | 0 | 0 | 1.4e-14 | – |
| `matlab-fan-ops-b` | `octave-fan-ops-b` | 151 | 151 | 0 | 0 | 1.4e-14 | – |
| `matlab-fan-ops-c` | `octave-fan-ops-c` | 151 | 151 | 0 | 0 | 7.1e-15 | – |
| `matlab-fan-ops-d` | `octave-fan-ops-d` | 151 | 151 | 0 | 0 | 1.4e-14 | – |
| `matlab-fan-ops-e` | `octave-fan-ops-e` | 151 | 117 | 34 | 0 | 7.1e-15 | 2.5e+01 |
| `matlab-fan-som-101` | `octave-fan-som-101` | 151 | 150 | 1 | 0 | 0 | 1.0e+00 |
| `matlab-mf-probe` | `octave-mf-probe` | 2115 | 2048 | 67 | 0 | 2.2e-16 | 1.0e+00 |
| `matlab-smooth-centroid-101` | `octave-smooth-centroid-101` | 81 | 81 | 0 | 0 | 3.6e-14 | – |
| `matlab-sugeno-const-wtaver` | `octave-sugeno-const-wtaver` | 122 | 118 | 0 | 4 | 1.4e-14 | – |
| `matlab-sugeno-const-wtaver-aggmax` | `octave-sugeno-const-wtaver-aggmax` | 122 | 93 | 25 | 4 | 1.4e-14 | 1.0e+01 |
| `matlab-sugeno-const-wtaver-alg` | `octave-sugeno-const-wtaver-alg` | 122 | 119 | 0 | 3 | 1.4e-14 | – |
| `matlab-sugeno-const-wtaver-min` | `octave-sugeno-const-wtaver-min` | 122 | 118 | 0 | 4 | 7.1e-15 | – |
| `matlab-sugeno-const-wtsum` | `octave-sugeno-const-wtsum` | 122 | 119 | 0 | 3 | 7.1e-15 | – |
| `matlab-sugeno-linear-wtaver` | `octave-sugeno-linear-wtaver` | 122 | 119 | 0 | 3 | 1.8e-15 | – |
| `matlab-sugeno-linear-wtsum` | `octave-sugeno-linear-wtsum` | 122 | 118 | 0 | 4 | 8.9e-16 | – |

Totals: 22 suite pairs, 5013 shared values: 4860 agree, 128 differ, 25 are Octave errors (no rule fired in a Sugeno system; MATLAB returns the middle of the output range). `conformance/NOTES.md` explains the differences.

## Excluded values (conformance/deviations.json)

Each entry selects values of one suite by a case predicate; they are evaluated and counted but not asserted. *Differ* counts the excluded values that are actually outside the suite's tolerance (the rest happen to agree).

| Entry | Suite | Kind | Predicate | Excluded | Differ | Reason |
|---|---|---|---|---|---|---|
| `fl-sugeno-aggmax-same-term` | `fl-sugeno-const-aggmax` | tool-semantics | `sameTermFiredTwice` | 12 | 4 | pyfuzzylite 8 combines the activations of fired rules that share a term with the output aggregation (here Maximum) before the weighted defuzzifier; Lotfi sums over every fired consequent (SPEC 2.5, FuzzyLite 6 / MATLAB). Informational suite. |
| `octave-sugeno-const-wtaver-no-rule` | `octave-sugeno-const-wtaver` | tool-error | tag = error; `noRuleFired` | 4 | 4 | evalfis raises an error when no Sugeno rule fires (its aggregated singleton set is empty); Lotfi returns the output default (SPEC 2.5), for .fis the middle of the range, which MATLAB R2026b returns. |
| `octave-sugeno-const-wtsum-no-rule` | `octave-sugeno-const-wtsum` | tool-error | tag = error; `noRuleFired` | 3 | 3 | evalfis raises an error when no Sugeno rule fires (its aggregated singleton set is empty); Lotfi returns the output default (SPEC 2.5), for .fis the middle of the range, which MATLAB R2026b returns. |
| `octave-sugeno-linear-wtaver-no-rule` | `octave-sugeno-linear-wtaver` | tool-error | tag = error; `noRuleFired` | 3 | 3 | evalfis raises an error when no Sugeno rule fires (its aggregated singleton set is empty); Lotfi returns the output default (SPEC 2.5), for .fis the middle of the range, which MATLAB R2026b returns. |
| `octave-sugeno-linear-wtsum-no-rule` | `octave-sugeno-linear-wtsum` | tool-error | tag = error; `noRuleFired` | 4 | 4 | evalfis raises an error when no Sugeno rule fires (its aggregated singleton set is empty); Lotfi returns the output default (SPEC 2.5), for .fis the middle of the range, which MATLAB R2026b returns. |
| `octave-sugeno-const-wtaver-min-no-rule` | `octave-sugeno-const-wtaver-min` | tool-error | tag = error; `noRuleFired` | 4 | 4 | evalfis raises an error when no Sugeno rule fires (its aggregated singleton set is empty); Lotfi returns the output default (SPEC 2.5), for .fis the middle of the range, which MATLAB R2026b returns. |
| `octave-sugeno-const-wtaver-alg-no-rule` | `octave-sugeno-const-wtaver-alg` | tool-error | tag = error; `noRuleFired` | 3 | 3 | evalfis raises an error when no Sugeno rule fires (its aggregated singleton set is empty); Lotfi returns the output default (SPEC 2.5), for .fis the middle of the range, which MATLAB R2026b returns. |
| `octave-sugeno-const-wtaver-aggmax-no-rule` | `octave-sugeno-const-wtaver-aggmax` | tool-error | tag = error; `noRuleFired` | 4 | 4 | evalfis raises an error when no Sugeno rule fires (its aggregated singleton set is empty); Lotfi returns the output default (SPEC 2.5), for .fis the middle of the range, which MATLAB R2026b returns. |
| `octave-sugeno-aggmax-same-term` | `octave-sugeno-const-wtaver-aggmax` | tool-semantics | `sameTermFiredTwice` | 49 | 25 | The toolkit merges singletons at equal locations with AggMethod (here max) before wtaver; Lotfi sums over every fired consequent (SPEC 2.5), as MATLAB R2026b does (its readfis replaces a Sugeno AggMethod by sum). Informational suite. |
| `octave-drastic-product-single-proposition` | `octave-fan-ops-e` | tool-bug | `singlePropositionPartial` | 44 | 34 | The toolkit's drastic_product of a one-element antecedent vector returns 0 unless the element is 1 (rule 5, 'humidity is humid'); the degree of a single proposition is the proposition's degree (T(a, 1) = a), which Lotfi uses; MATLAB passes 1 for the unused input of an AND rule, which gives the same. |
| `octave-dsigmf-clamp` | `octave-mf-probe` | tool-semantics | −∞ ≤ x ≤ 5; outputs m_dsigmfbig | 68 | 67 | The toolkit's dsigmf clamps f1 - f2 to [0, 1]; Lotfi reads dsigmf as \|f1 - f2\|, as MATLAB R2026b and FuzzyLite's SigmoidDifference do. They differ exactly where f1 < f2, which for dsigmfbig [3 2 -3 8] is x < 5. |
| `sk-bisector-301-gap-bookkeeping` | `sk-tipper-bisector-301` | tool-bug | `skfuzzyBisectorAfterGap` | 5 | 5 | skfuzzy 0.5.0 bisector reads the area left of the crossing segment from a table that holds 0 for skipped zero-area segments, so when the crossing segment follows a gap it solves for the whole half area inside one segment (e.g. 15 + sqrt(50) = 22.07 for a set symmetric about 12.5). |
| `sk-bisector-1001-gap-bookkeeping` | `sk-tipper-bisector-1001` | tool-bug | `skfuzzyBisectorAfterGap` | 5 | 5 | skfuzzy 0.5.0 bisector reads the area left of the crossing segment from a table that holds 0 for skipped zero-area segments, so when the crossing segment follows a gap it solves for the whole half area inside one segment (e.g. 15 + sqrt(50) = 22.07 for a set symmetric about 12.5). |
| `skctrl-bisector-not-unique` | `skctrl-tipper-bisector` | tool-semantics | `bisectorNotUnique` | 3 | 3 | Half the area lies left of a zero-membership gap, so every point of the gap is a bisector: skfuzzy returns (about) the gap's left end, Lotfi's exact mode the gap midpoint (SPEC 2.4). |
| `matlab-sugeno-rule-without-output-dispatch-wtaver` | `matlab-dispatch-wtaver` | tool-bug | `ruleWithoutOutputFired` | 126 | 92 | MATLAB's evalfis counts a fired rule that leaves this output out (index 0) in the output's weighted average as if it proposed 0 (rules a=10 and b=20 both firing give a = b = 6.67); Lotfi averages over the rules that conclude the output (SPEC 2.5). |
| `matlab-sugeno-rule-without-output-dispatch-wtsum` | `matlab-dispatch-wtsum` | tool-bug | `noRuleFired` | 10 | 10 | MATLAB's evalfis treats a fired rule that leaves this output out (index 0) as a fired rule proposing 0, so wtsum is 0 instead of the output default when only such rules fire; Lotfi applies the default when no rule concluding the output fired (SPEC 2.5). |
| `matlab-sugeno-rule-without-output-written-wtaver` | `matlab-written-sugeno-wtaver` | tool-bug | `ruleWithoutOutputFired` | 96 | 95 | MATLAB's evalfis counts a fired rule that leaves this output out (index 0) in the output's weighted average as if it proposed 0 (rules a=10 and b=20 both firing give a = b = 6.67); Lotfi averages over the rules that conclude the output (SPEC 2.5). |
| `matlab-sugeno-rule-without-output-lotfi-wtsum` | `matlab-reads-lotfi-sugeno-wtsum` | tool-bug | `noRuleFired` | 2 | 2 | MATLAB's evalfis treats a fired rule that leaves this output out (index 0) as a fired rule proposing 0, so wtsum is 0 instead of the output default when only such rules fire; Lotfi applies the default when no rule concluding the output fired (SPEC 2.5). |
| `matlab-trapmf-rounding-som-101` | `matlab-fan-som-101` | tool-semantics | 1 listed input vectors | 1 | 1 | MATLAB's trapmf/trimf multiply by the reciprocal of the slope width: cold [-5 0 8 18] at 12 is 6*(1/10) = 0.6000000000000001, slow [0 15 40] at 9 is 0.6, so the clipped plateau starts one sample later than with Lotfi's quotients (0.6 for both). |
| `matlab-trapmf-rounding-som-1001` | `matlab-fan-som-1001` | tool-semantics | 1 listed input vectors | 1 | 1 | MATLAB's trapmf/trimf multiply by the reciprocal of the slope width: cold [-5 0 8 18] at 12 is 6*(1/10) = 0.6000000000000001, slow [0 15 40] at 9 is 0.6, so the clipped plateau starts one sample later than with Lotfi's quotients (0.6 for both). |
| `matlab-trapmf-rounding-lom-101` | `matlab-fan-lom-101` | tool-semantics | 1 listed input vectors | 1 | 1 | MATLAB's trapmf/trimf multiply by the reciprocal of the slope width: cold [-5 0 8 18] at 12 is 6*(1/10) = 0.6000000000000001, slow [0 15 40] at 25 is 15*(1/25) = 0.6, so the clipped plateau ends one sample earlier than with Lotfi's quotients (0.6 for both). |
| `matlab-trapmf-rounding-lom-1001` | `matlab-fan-lom-1001` | tool-semantics | 1 listed input vectors | 1 | 1 | MATLAB's trapmf/trimf multiply by the reciprocal of the slope width: cold [-5 0 8 18] at 12 is 6*(1/10) = 0.6000000000000001, slow [0 15 40] at 25 is 15*(1/25) = 0.6, so the clipped plateau ends one sample earlier than with Lotfi's quotients (0.6 for both). |

Totals by kind: tool-semantics 8 entries / 136 values, tool-error 7 entries / 25 values, tool-bug 7 entries / 288 values.

## Exact mode against brute-force integration

Lotfi's exact results for every exactly integrable Mamdani suite were recomputed by an independent brute-force evaluator (`tests/Lotfi.Conformance.Tests/Harness/BruteForce.cs`: own antecedent evaluation, own implication/aggregation formulas, 2,000,000 midpoint samples per output with compensated sums; it shares no code with Lotfi's pipelines or sampling schemes). 99 suites, 18859 values, 916 of them "no rule fired" (both sides use the output default).

| Defuzzifier | Values | Max \|exact − brute force\| | Max where no segment is narrower than h | Bound (h = range / samples) | Failures |
|---|---|---|---|---|---|
| Centroid | 8010 | 3.8e-08 | 2.4e-09 | 10⁻³ h (+ sub-cell allowance for 314) | 0 |
| Bisector | 3475 | 3.8e-08 | 2.1e-09 | 0.05 h (+ sub-cell allowance for 172) | 0 |
| MeanOfMaxima | 2196 | 3.0e-10 | 3.0e-10 | 10⁻³ h | 0 |
| SmallestOfMaxima | 1922 | 6.0e-10 | 6.0e-10 | 10⁻³ h | 0 |
| LargestOfMaxima | 2340 | 6.0e-10 | 6.0e-10 | 10⁻³ h | 0 |

The brute-force maxima start from the samples near the top and are refined by bisection on the aggregated membership function (plateau ends, jumps and isolated peaks to rounding precision); centroid and bisector are pure midpoint-rule integrals. A midpoint sample cannot see a segment narrower than one cell (a full-height ramp under a clip at an activation of 10⁻⁸); for a set with such segments the bound adds their mass times the largest shift it can cause (`BruteForceValidation.SubCellAllowance`).

## Every suite

| Suite | Reference | Integration | Tolerance | Cases | Compared | Excluded | Max \|Δ\| | Distance from exact (max / mean) | Result |
|---|---|---|---|---|---|---|---|---|---|
| `fl-default-lock` | pyfuzzylite 8.0.6 | midpoint 300 | 1.0e-09 | 127 | 508 | 0 | 1.8e-13 | 1.4e-14 / 4.5e-15 | pass |
| `fl-defuzz-bisector-100` | pyfuzzylite 8.0.6 | midpoint 100 | 1.0e-09 | 137 | 137 | 0 | 0 | 2.4e+00 / 1.4e-01 | pass |
| `fl-defuzz-bisector-1000` | pyfuzzylite 8.0.6 | midpoint 1000 | 1.0e-09 | 137 | 137 | 0 | 0 | 2.5e-02 / 1.4e-02 | pass |
| `fl-defuzz-centroid-100` | pyfuzzylite 8.0.6 | midpoint 100 | 1.0e-09 | 137 | 137 | 0 | 3.6e-14 | 6.4e-03 / 8.4e-04 | pass |
| `fl-defuzz-centroid-1000` | pyfuzzylite 8.0.6 | midpoint 1000 | 1.0e-09 | 137 | 137 | 0 | 2.7e-13 | 8.6e-05 / 9.3e-06 | pass |
| `fl-defuzz-lom-100` | pyfuzzylite 8.0.6 | midpoint 100 | 1.0e-09 | 137 | 137 | 0 | 0 | 2.3e-01 / 1.3e-01 | pass |
| `fl-defuzz-lom-1000` | pyfuzzylite 8.0.6 | midpoint 1000 | 1.0e-09 | 137 | 137 | 0 | 0 | 2.4e-02 / 1.3e-02 | pass |
| `fl-defuzz-mom-100` | pyfuzzylite 8.0.6 | midpoint 100 | 1.0e-09 | 137 | 137 | 0 | 0 | 1.8e-15 / 6.5e-17 | pass |
| `fl-defuzz-mom-1000` | pyfuzzylite 8.0.6 | midpoint 1000 | 1.0e-09 | 137 | 137 | 0 | 3.6e-15 | 1.2e-02 / 7.6e-03 | pass |
| `fl-defuzz-som-100` | pyfuzzylite 8.0.6 | midpoint 100 | 1.0e-09 | 137 | 137 | 0 | 0 | 2.3e-01 / 1.3e-01 | pass |
| `fl-defuzz-som-1000` | pyfuzzylite 8.0.6 | midpoint 1000 | 1.0e-09 | 137 | 137 | 0 | 0 | 2.5e-02 / 1.3e-02 | pass |
| `fl-fan-default` | pyfuzzylite 8.0.6 | midpoint 500 | 1.0e-09 | 125 | 125 | 0 | 4.1e-13 | 2.7e-04 / 5.3e-05 | pass |
| `fl-fan-ops-a` | pyfuzzylite 8.0.6 | midpoint 500 | 1.0e-09 | 125 | 125 | 0 | 2.1e-13 | 1.5e-04 / 1.3e-05 | pass |
| `fl-fan-ops-b` | pyfuzzylite 8.0.6 | midpoint 500 | 1.0e-09 | 125 | 125 | 0 | 9.2e-14 | 1.4e-03 / 1.3e-04 | pass |
| `fl-fan-ops-c` | pyfuzzylite 8.0.6 | midpoint 500 | 1.0e-09 | 125 | 125 | 0 | 4.5e-13 | 4.5e-04 / 6.1e-05 | pass |
| `fl-fan-ops-d` | pyfuzzylite 8.0.6 | midpoint 500 | 1.0e-09 | 125 | 125 | 0 | 8.5e-14 | – | pass |
| `fl-fan-ops-e` | pyfuzzylite 8.0.6 | midpoint 500 | 1.0e-09 | 125 | 125 | 0 | 1.1e-13 | – | pass |
| `fl-fan-ops-f` | pyfuzzylite 8.0.6 | midpoint 500 | 1.0e-09 | 125 | 125 | 0 | 2.3e-13 | – | pass |
| `fl-fan-ops-g` | pyfuzzylite 8.0.6 | midpoint 500 | 1.0e-09 | 125 | 125 | 0 | 1.1e-13 | 1.2e-04 / 1.3e-05 | pass |
| `fl-hedges` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 141 | 3384 | 0 | 0 | – | pass |
| `fl-logic-algebraic` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 185 | 2405 | 0 | 0 | – | pass |
| `fl-logic-bounded` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 185 | 2405 | 0 | 0 | – | pass |
| `fl-logic-drastic` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 185 | 2405 | 0 | 0 | – | pass |
| `fl-logic-einstein` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 185 | 2405 | 0 | 0 | – | pass |
| `fl-logic-hamacher` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 185 | 2405 | 0 | 0 | – | pass |
| `fl-logic-min-normalizedsum` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 185 | 2405 | 0 | 0 | – | pass |
| `fl-logic-min-unboundedsum` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 185 | 2405 | 0 | 0 | – | pass |
| `fl-logic-minmax` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 185 | 2405 | 0 | 0 | – | pass |
| `fl-logic-nilpotent` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 185 | 2405 | 0 | 0 | – | pass |
| `fl-npc-brain` | pyfuzzylite 8.0.6 | midpoint | 1.0e-09 | 191 | 573 | 0 | 2.8e-15 | 3.3e-03 / 1.6e-03 | pass |
| `fl-sugeno-const` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 129 | 387 | 0 | 3.6e-15 | – | pass |
| `fl-sugeno-const-aggmax` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 129 | 375 | 12 | 0 | – | pass |
| `fl-sugeno-linear` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 127 | 254 | 0 | 3.6e-15 | – | pass |
| `fl-terms` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 146 | 4964 | 0 | 2.2e-16 | – | pass |
| `fl-terms-oor` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 8 | 272 | 0 | 0 | – | pass |
| `fl-thermostat` | pyfuzzylite 8.0.6 | midpoint 500 | 1.0e-09 | 165 | 165 | 0 | 7.5e-13 | – | pass |
| `fl-tsukamoto-smooth` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 81 | 81 | 0 | 0 | – | pass |
| `fl-tsukamoto-valve` | pyfuzzylite 8.0.6 | none | 1.0e-12 | 166 | 166 | 0 | 0 | – | pass |
| `fl-unicode` | pyfuzzylite 8.0.6 | midpoint 500 | 1.0e-09 | 137 | 137 | 0 | 1.4e-13 | 2.1e-04 / 2.1e-05 | pass |
| `sk-fan-centroid-501` | scikit-fuzzy 0.5.0 | trapezoid 501 | 1.0e-09 | 125 | 125 | 0 | 3.1e-13 | 6.6e-04 / 7.6e-05 | pass |
| `sk-terms` | scikit-fuzzy 0.5.0 | none | 1.0e-12 | 145 | 1885 | 0 | 0 | – | pass |
| `sk-tipper-bisector-1001` | scikit-fuzzy 0.5.0 | trapezoid 1001 | 1.0e-09 | 137 | 132 | 5 | 0 | 9.3e-05 / 1.0e-05 | pass |
| `sk-tipper-bisector-301` | scikit-fuzzy 0.5.0 | trapezoid 301 | 1.0e-09 | 137 | 132 | 5 | 0 | 6.9e-04 / 8.7e-05 | pass |
| `sk-tipper-centroid-1001` | scikit-fuzzy 0.5.0 | trapezoid 1001 | 1.0e-09 | 137 | 137 | 0 | 4.2e-13 | 9.3e-05 / 1.6e-05 | pass |
| `sk-tipper-centroid-301` | scikit-fuzzy 0.5.0 | trapezoid 301 | 1.0e-09 | 137 | 137 | 0 | 1.3e-13 | 8.7e-04 / 1.2e-04 | pass |
| `sk-tipper-centroid-prodimp-301` | scikit-fuzzy 0.5.0 | trapezoid 301 | 1.0e-09 | 137 | 137 | 0 | 3.6e-14 | 1.8e-04 / 4.4e-05 | pass |
| `sk-tipper-lom-301` | scikit-fuzzy 0.5.0 | trapezoid 301 | 1.0e-09 | 137 | 137 | 0 | 0 | 7.9e-02 / 1.1e-02 | pass |
| `sk-tipper-mom-301` | scikit-fuzzy 0.5.0 | trapezoid 301 | 1.0e-09 | 137 | 137 | 0 | 1.8e-15 | 4.2e-02 / 3.6e-03 | pass |
| `sk-tipper-som-301` | scikit-fuzzy 0.5.0 | trapezoid 301 | 1.0e-09 | 137 | 137 | 0 | 0 | 8.3e-02 / 1.9e-02 | pass |
| `sk-unicode-centroid-301` | scikit-fuzzy 0.5.0 | trapezoid 301 | 1.0e-09 | 137 | 137 | 0 | 1.3e-13 | 1.2e-03 / 2.4e-04 | pass |
| `skctrl-tipper-bisector` | scikit-fuzzy 0.5.0 | exact (vs trapezoid 2501) | 2.0e-05 | 125 | 122 | 3 | 6.1e-06 | 6.1e-06 / 6.4e-07 | pass |
| `skctrl-tipper-centroid` | scikit-fuzzy 0.5.0 | exact (vs trapezoid 2501) | 1.0e-05 | 125 | 125 | 0 | 3.5e-06 | 3.5e-06 / 3.4e-07 | pass |
| `skctrl-tipper-gauss-coarse` | scikit-fuzzy 0.5.0 | exact (vs trapezoid 51) | 2.0e-01 | 125 | 125 | 0 | 7.2e-02 | 7.2e-02 / 8.2e-03 | pass |
| `skctrl-tipper-gauss-fine` | scikit-fuzzy 0.5.0 | exact (vs trapezoid 2501) | 5.0e-05 | 125 | 125 | 0 | 1.6e-05 | 1.6e-05 / 1.6e-06 | pass |
| `matlab-dispatch-wtaver` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 128 | 130 | 126 | 5.7e-14 | – | pass |
| `matlab-dispatch-wtsum` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 128 | 246 | 10 | 5.7e-14 | – | pass |
| `matlab-fan-bisector-1001` | matlab-fuzzy-logic-toolbox 26.2 | riemann 1001 | 1.0e-09 | 155 | 155 | 0 | 0 | 5.0e-02 / 2.8e-02 | pass |
| `matlab-fan-bisector-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 0 | 5.0e-01 / 3.0e-01 | pass |
| `matlab-fan-bisector-11` | matlab-fuzzy-logic-toolbox 26.2 | riemann 11 | 1.0e-09 | 155 | 155 | 0 | 0 | 7.1e+00 / 2.3e+00 | pass |
| `matlab-fan-builtin-ops-a` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 1.4e-14 | 5.0e-14 / 1.0e-14 | pass |
| `matlab-fan-builtin-ops-b` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 3.6e-14 | – | pass |
| `matlab-fan-builtin-ops-c` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 1.4e-14 | – | pass |
| `matlab-fan-builtin-ops-d` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 1.4e-14 | 4.2e-03 / 8.9e-04 | pass |
| `matlab-fan-builtin-ops-e` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 1.1e-13 | 2.1e-02 / 4.6e-03 | pass |
| `matlab-fan-builtin-ops-f` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 2.1e-14 | 1.5e-02 / 4.3e-03 | pass |
| `matlab-fan-centroid-1001` | matlab-fuzzy-logic-toolbox 26.2 | riemann 1001 | 1.0e-09 | 155 | 155 | 0 | 7.1e-15 | 2.5e-04 / 2.3e-05 | pass |
| `matlab-fan-centroid-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 1.4e-14 | 2.4e-02 / 4.8e-03 | pass |
| `matlab-fan-centroid-11` | matlab-fuzzy-logic-toolbox 26.2 | riemann 11 | 1.0e-09 | 155 | 155 | 0 | 1.4e-14 | 1.6e+00 / 5.1e-01 | pass |
| `matlab-fan-centroid-5001` | matlab-fuzzy-logic-toolbox 26.2 | riemann 5001 | 1.0e-09 | 155 | 155 | 0 | 7.1e-15 | 7.5e-06 / 7.6e-07 | pass |
| `matlab-fan-lom-1001` | matlab-fuzzy-logic-toolbox 26.2 | riemann 1001 | 1.0e-09 | 155 | 154 | 1 | 0 | 8.2e-02 / 3.4e-03 | pass |
| `matlab-fan-lom-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 154 | 1 | 0 | 8.1e-01 / 3.7e-02 | pass |
| `matlab-fan-lom-11` | matlab-fuzzy-logic-toolbox 26.2 | riemann 11 | 1.0e-09 | 155 | 155 | 0 | 0 | 3.5e+01 / 5.2e+00 | pass |
| `matlab-fan-mom-1001` | matlab-fuzzy-logic-toolbox 26.2 | riemann 1001 | 1.0e-09 | 155 | 155 | 0 | 7.1e-15 | 3.3e-02 / 1.8e-03 | pass |
| `matlab-fan-mom-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 0 | 1.9e+00 / 4.4e-02 | pass |
| `matlab-fan-mom-11` | matlab-fuzzy-logic-toolbox 26.2 | riemann 11 | 1.0e-09 | 155 | 155 | 0 | 0 | 2.0e+01 / 5.1e+00 | pass |
| `matlab-fan-ops-a` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 1.4e-14 | 4.8e-03 / 9.0e-04 | pass |
| `matlab-fan-ops-b` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 1.4e-14 | 3.8e-02 / 1.0e-02 | pass |
| `matlab-fan-ops-c` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 7.1e-15 | – | pass |
| `matlab-fan-ops-d` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 1.4e-14 | 9.5e-03 / 2.5e-03 | pass |
| `matlab-fan-ops-e` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 155 | 0 | 1.4e-14 | 2.4e-02 / 5.0e-03 | pass |
| `matlab-fan-som-1001` | matlab-fuzzy-logic-toolbox 26.2 | riemann 1001 | 1.0e-09 | 155 | 154 | 1 | 0 | 1.0e-01 / 5.2e-03 | pass |
| `matlab-fan-som-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 155 | 154 | 1 | 0 | 1.0e+00 / 4.7e-02 | pass |
| `matlab-fan-som-11` | matlab-fuzzy-logic-toolbox 26.2 | riemann 11 | 1.0e-09 | 155 | 155 | 0 | 0 | 3.8e+01 / 7.9e+00 | pass |
| `matlab-hvac-bisector-1001` | matlab-fuzzy-logic-toolbox 26.2 | riemann 1001 | 1.0e-09 | 171 | 513 | 0 | 0 | 1.7e+00 / 2.0e-01 | pass |
| `matlab-hvac-bisector-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 171 | 513 | 0 | 0 | 1.5e+01 / 1.2e+00 | pass |
| `matlab-hvac-centroid-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 171 | 513 | 0 | 6.8e-13 | 7.6e+00 / 1.5e+00 | pass |
| `matlab-hvac-lom-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 171 | 513 | 0 | 0 | 2.9e+01 / 3.2e+00 | pass |
| `matlab-hvac-mom-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 171 | 513 | 0 | 3.6e-15 | 8.0e+00 / 7.1e-01 | pass |
| `matlab-hvac-som-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 171 | 513 | 0 | 0 | 2.0e+01 / 3.6e+00 | pass |
| `matlab-mf-probe` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 143 | 2145 | 0 | 2.2e-16 | – | pass |
| `matlab-mf-probe-full` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 161 | 3864 | 0 | 2.2e-16 | – | pass |
| `matlab-reads-lotfi-directives-1001` | matlab-fuzzy-logic-toolbox 26.2 | riemann 1001 | 1.0e-09 | 121 | 121 | 0 | 1.4e-14 | 7.0e-05 / 8.9e-06 | pass |
| `matlab-reads-lotfi-lom-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 171 | 342 | 0 | 0 | – | pass |
| `matlab-reads-lotfi-mamdani-1001` | matlab-fuzzy-logic-toolbox 26.2 | riemann 1001 | 1.0e-09 | 171 | 342 | 0 | 2.8e-14 | – | pass |
| `matlab-reads-lotfi-mamdani-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 171 | 342 | 0 | 5.0e-14 | – | pass |
| `matlab-reads-lotfi-mom-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 171 | 342 | 0 | 7.1e-15 | – | pass |
| `matlab-reads-lotfi-ops-bisector-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 171 | 342 | 0 | 0 | – | pass |
| `matlab-reads-lotfi-som-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 171 | 342 | 0 | 0 | – | pass |
| `matlab-reads-lotfi-sugeno-wtaver` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 171 | 342 | 0 | 4.5e-13 | – | pass |
| `matlab-reads-lotfi-sugeno-wtsum` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 171 | 340 | 2 | 4.5e-13 | – | pass |
| `matlab-shoulders-bisector-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 130 | 130 | 0 | 0 | 1.2e+00 / 3.1e-01 | pass |
| `matlab-shoulders-bisector-11` | matlab-fuzzy-logic-toolbox 26.2 | riemann 11 | 1.0e-09 | 130 | 130 | 0 | 0 | 1.6e+01 / 2.7e+00 | pass |
| `matlab-shoulders-centroid-1001` | matlab-fuzzy-logic-toolbox 26.2 | riemann 1001 | 1.0e-09 | 130 | 130 | 0 | 2.8e-14 | 5.9e-02 / 2.6e-02 | pass |
| `matlab-shoulders-centroid-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 130 | 130 | 0 | 2.8e-14 | 5.9e-01 / 2.6e-01 | pass |
| `matlab-shoulders-lom-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 130 | 130 | 0 | 0 | 9.6e-01 / 1.3e-01 | pass |
| `matlab-shoulders-mom-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 130 | 130 | 0 | 0 | 7.9e+00 / 1.7e-01 | pass |
| `matlab-shoulders-som-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 130 | 130 | 0 | 0 | 9.6e-01 / 1.6e-01 | pass |
| `matlab-smooth-centroid-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 83 | 83 | 0 | 3.6e-14 | – | pass |
| `matlab-sugeno-const-wtaver` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 126 | 126 | 0 | 1.4e-14 | – | pass |
| `matlab-sugeno-const-wtaver-aggmax` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 126 | 126 | 0 | 1.4e-14 | – | pass |
| `matlab-sugeno-const-wtaver-alg` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 126 | 126 | 0 | 1.4e-14 | – | pass |
| `matlab-sugeno-const-wtaver-min` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 126 | 126 | 0 | 7.1e-15 | – | pass |
| `matlab-sugeno-const-wtaver-probor` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 126 | 126 | 0 | 7.1e-15 | – | pass |
| `matlab-sugeno-const-wtsum` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 126 | 126 | 0 | 7.1e-15 | – | pass |
| `matlab-sugeno-linear-wtaver` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 126 | 126 | 0 | 1.8e-15 | – | pass |
| `matlab-sugeno-linear-wtsum` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 126 | 126 | 0 | 8.9e-16 | – | pass |
| `matlab-written-bisector-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 125 | 250 | 0 | 0 | – | pass |
| `matlab-written-lom-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 125 | 250 | 0 | 0 | – | pass |
| `matlab-written-mamdani-1001` | matlab-fuzzy-logic-toolbox 26.2 | riemann 1001 | 1.0e-09 | 125 | 250 | 0 | 2.8e-14 | – | pass |
| `matlab-written-mamdani-101` | matlab-fuzzy-logic-toolbox 26.2 | riemann 101 | 1.0e-09 | 125 | 250 | 0 | 2.8e-14 | – | pass |
| `matlab-written-sugeno-wtaver` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 125 | 154 | 96 | 1.1e-16 | – | pass |
| `matlab-written-sugeno-wtsum` | matlab-fuzzy-logic-toolbox 26.2 | none | 1.0e-12 | 125 | 250 | 0 | 2.2e-16 | – | pass |
| `octave-fan-bisector-1001` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 1001 | 1.0e-09 | 151 | 151 | 0 | 0 | 5.0e-02 / 2.8e-02 | pass |
| `octave-fan-bisector-101` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 101 | 1.0e-09 | 151 | 151 | 0 | 0 | 5.0e-01 / 3.0e-01 | pass |
| `octave-fan-centroid-1001` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 1001 | 1.0e-09 | 151 | 151 | 0 | 1.4e-14 | 2.5e-04 / 2.3e-05 | pass |
| `octave-fan-centroid-101` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 101 | 1.0e-09 | 151 | 151 | 0 | 0 | 2.4e-02 / 4.8e-03 | pass |
| `octave-fan-lom-101` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 101 | 1.0e-09 | 151 | 151 | 0 | 0 | 8.1e-01 / 3.6e-02 | pass |
| `octave-fan-mom-1001` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 1001 | 1.0e-09 | 151 | 151 | 0 | 0 | 3.3e-02 / 1.5e-03 | pass |
| `octave-fan-mom-101` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 101 | 1.0e-09 | 151 | 151 | 0 | 0 | 1.9e+00 / 4.2e-02 | pass |
| `octave-fan-ops-a` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 101 | 1.0e-09 | 151 | 151 | 0 | 0 | 4.8e-03 / 9.1e-04 | pass |
| `octave-fan-ops-b` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 101 | 1.0e-09 | 151 | 151 | 0 | 7.1e-15 | 3.8e-02 / 1.0e-02 | pass |
| `octave-fan-ops-c` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 101 | 1.0e-09 | 151 | 151 | 0 | 0 | – | pass |
| `octave-fan-ops-d` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 101 | 1.0e-09 | 151 | 151 | 0 | 7.1e-15 | 9.5e-03 / 2.6e-03 | pass |
| `octave-fan-ops-e` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 101 | 1.0e-09 | 151 | 107 | 44 | 0 | 1.5e-02 / 3.2e-03 | pass |
| `octave-fan-som-101` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 101 | 1.0e-09 | 151 | 151 | 0 | 0 | 1.0e+00 / 4.1e-02 | pass |
| `octave-mf-probe` | octave-fuzzy-logic-toolkit 0.6.2 | none | 1.0e-12 | 141 | 2047 | 68 | 1.1e-16 | – | pass |
| `octave-smooth-centroid-101` | octave-fuzzy-logic-toolkit 0.6.2 | riemann 101 | 1.0e-09 | 81 | 81 | 0 | 1.4e-14 | – | pass |
| `octave-sugeno-const-wtaver` | octave-fuzzy-logic-toolkit 0.6.2 | none | 1.0e-12 | 122 | 118 | 4 | 7.1e-15 | – | pass |
| `octave-sugeno-const-wtaver-aggmax` | octave-fuzzy-logic-toolkit 0.6.2 | none | 1.0e-12 | 122 | 69 | 53 | 0 | – | pass |
| `octave-sugeno-const-wtaver-alg` | octave-fuzzy-logic-toolkit 0.6.2 | none | 1.0e-12 | 122 | 119 | 3 | 7.1e-15 | – | pass |
| `octave-sugeno-const-wtaver-min` | octave-fuzzy-logic-toolkit 0.6.2 | none | 1.0e-12 | 122 | 118 | 4 | 7.1e-15 | – | pass |
| `octave-sugeno-const-wtsum` | octave-fuzzy-logic-toolkit 0.6.2 | none | 1.0e-12 | 122 | 119 | 3 | 3.6e-15 | – | pass |
| `octave-sugeno-linear-wtaver` | octave-fuzzy-logic-toolkit 0.6.2 | none | 1.0e-12 | 122 | 119 | 3 | 1.8e-15 | – | pass |
| `octave-sugeno-linear-wtsum` | octave-fuzzy-logic-toolkit 0.6.2 | none | 1.0e-12 | 122 | 118 | 4 | 8.9e-16 | – | pass |
| `lotfi-default-lock` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 125 | 500 | 0 | 0 | – | pass |
| `lotfi-edge-cases` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 123 | 615 | 0 | 0 | – | pass |
| `lotfi-fan` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 125 | 125 | 0 | 0 | – | pass |
| `lotfi-fan-ops-a` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 125 | 125 | 0 | 0 | – | pass |
| `lotfi-fan-ops-b` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 125 | 125 | 0 | 0 | – | pass |
| `lotfi-fan-ops-c` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 125 | 125 | 0 | 0 | – | pass |
| `lotfi-fan-ops-d-auto` | lotfi 0.1.0 | auto 1024 | 1.0e-12 rel. | 125 | 125 | 0 | 0 | – | pass |
| `lotfi-fan-ops-e-auto` | lotfi 0.1.0 | auto 1024 | 1.0e-12 rel. | 125 | 125 | 0 | 0 | – | pass |
| `lotfi-fan-ops-g` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 125 | 125 | 0 | 0 | – | pass |
| `lotfi-hedges` | lotfi 0.1.0 | none | 1.0e-12 rel. | 147 | 3528 | 0 | 0 | – | pass |
| `lotfi-logic-algebraic` | lotfi 0.1.0 | none | 1.0e-12 rel. | 185 | 2405 | 0 | 0 | – | pass |
| `lotfi-logic-bounded` | lotfi 0.1.0 | none | 1.0e-12 rel. | 185 | 2405 | 0 | 0 | – | pass |
| `lotfi-logic-drastic` | lotfi 0.1.0 | none | 1.0e-12 rel. | 185 | 2405 | 0 | 0 | – | pass |
| `lotfi-logic-einstein` | lotfi 0.1.0 | none | 1.0e-12 rel. | 185 | 2405 | 0 | 0 | – | pass |
| `lotfi-logic-hamacher` | lotfi 0.1.0 | none | 1.0e-12 rel. | 185 | 2405 | 0 | 0 | – | pass |
| `lotfi-logic-min-normalizedsum` | lotfi 0.1.0 | none | 1.0e-12 rel. | 185 | 2405 | 0 | 0 | – | pass |
| `lotfi-logic-min-unboundedsum` | lotfi 0.1.0 | none | 1.0e-12 rel. | 185 | 2405 | 0 | 0 | – | pass |
| `lotfi-logic-minmax` | lotfi 0.1.0 | none | 1.0e-12 rel. | 185 | 2405 | 0 | 0 | – | pass |
| `lotfi-logic-nilpotent` | lotfi 0.1.0 | none | 1.0e-12 rel. | 185 | 2405 | 0 | 0 | – | pass |
| `lotfi-lukasiewicz` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 125 | 500 | 0 | 0 | – | pass |
| `lotfi-npc-brain` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 191 | 573 | 0 | 0 | – | pass |
| `lotfi-product-sum` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 125 | 375 | 0 | 0 | – | pass |
| `lotfi-smooth-auto` | lotfi 0.1.0 | auto 1024 | 1.0e-12 rel. | 125 | 375 | 0 | 0 | – | pass |
| `lotfi-sugeno-const` | lotfi 0.1.0 | none | 1.0e-12 rel. | 125 | 375 | 0 | 0 | – | pass |
| `lotfi-sugeno-linear` | lotfi 0.1.0 | none | 1.0e-12 rel. | 125 | 250 | 0 | 0 | – | pass |
| `lotfi-terms` | lotfi 0.1.0 | none | 1.0e-12 rel. | 147 | 4998 | 0 | 0 | – | pass |
| `lotfi-thermostat-auto` | lotfi 0.1.0 | auto 1024 | 1.0e-12 rel. | 165 | 165 | 0 | 0 | – | pass |
| `lotfi-tipper-bisector` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 137 | 137 | 0 | 0 | – | pass |
| `lotfi-tipper-centroid` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 137 | 137 | 0 | 0 | – | pass |
| `lotfi-tipper-lom` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 137 | 137 | 0 | 0 | – | pass |
| `lotfi-tipper-mom` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 137 | 137 | 0 | 0 | – | pass |
| `lotfi-tipper-prodimp` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 137 | 137 | 0 | 0 | – | pass |
| `lotfi-tipper-som` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 137 | 137 | 0 | 0 | – | pass |
| `lotfi-tsukamoto-heights` | lotfi 0.1.0 | none | 1.0e-12 rel. | 125 | 250 | 0 | 0 | – | pass |
| `lotfi-tsukamoto-smooth` | lotfi 0.1.0 | none | 1.0e-12 rel. | 63 | 63 | 0 | 0 | – | pass |
| `lotfi-tsukamoto-valve` | lotfi 0.1.0 | none | 1.0e-12 rel. | 165 | 165 | 0 | 0 | – | pass |
| `lotfi-unicode` | lotfi 0.1.0 | exact | 1.0e-12 rel. | 137 | 137 | 0 | 0 | – | pass |
| `lotfi-unity-npc-brain` | lotfi 0.1.0 | auto 1024 | 1.0e-12 rel. | 409 | 818 | 0 | 0 | – | pass |

