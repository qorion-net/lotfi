# Lotfi numerical conformance suite

Golden files produced by running established fuzzy-logic tools; the C# library and the C++ port are tested against
them. The golden format is defined in `docs/design/SPEC.md` section 4. [`NOTES.md`](NOTES.md) describes, per tool,
how the numbers are computed; read it before aligning a compatibility mode. Overview and results:
[docs/conformance.md](../docs/conformance.md).

```text
models/                    hand-written models (original work, UTF-8 without BOM, LF)
models/generated/          mechanical variants and probe models written by generators/make_models.py
models/lotfi/              original models for the lotfi-* suites (operators and edge cases the other models lack)
models/written-by-matlab/  systems built in MATLAB code (generators/matlab_build.m), written by MATLAB's writeFIS
models/written-by-lotfi/   systems built with the C# API (Harness/FisExports.cs), written by Lotfi's FisFormat.Write
models/written-by-lotfi-fll/  what the C# writer (FuzzySystem.ToFll) makes of every .fll model above and of the Unity
                           NPC brain, plus synthetic/numbers.fll; index.txt pairs each file with its source. The C++
                           document writer must produce the same bytes (cpp/tests/document_tests.cpp)
generators/                Python (run with uv), Octave and MATLAB scripts; Lotfi.GoldenGen (C#: lotfi-* files,
                           the written-by-lotfi models, REPORT.md and the README summary tables)
golden/                    144 reference-tool suites + 38 lotfi-* suites, golden/<suite>.json
deviations.json    reviewed list of reference-tool behaviours Lotfi deliberately does not reproduce
REPORT.md          conformance report generated from an actual run (do not edit by hand)
```

## Running the tests

```sh
dotnet test tests/Lotfi.Conformance.Tests                                     # net10.0 and net8.0
dotnet test tests/Lotfi.Conformance.Tests -f net10.0 -p:LotfiTestNetStandard=true   # against the netstandard2.1 build
dotnet test tests/Lotfi.Conformance.Tests --logger "console;verbosity=detailed"     # print the per-suite summaries
```

Add `--artifacts-path <dir>` when several builds run in parallel. The golden files, models and `deviations.json` are
linked into the test output, not copied.

| Test class | What it does |
|---|---|
| `GoldenSuiteTests` | One test per golden file. Reads the model through the public IO API (`FllFormat`/`FisFormat`) with the suite's integration in the read options (`midpoint`/`riemann`/`trapezoid` n, `compare: exact` -> `Integration.Exact`, `exact`/`auto` for `lotfi-*`, the model's own resolutions when `resolution` is absent). Every value that no deviation entry selects must be within the suite's tolerance; Octave bisector suites are compared with `outDerivedX`. Prints, per suite, the values compared and excluded (per deviation entry, with how many excluded values actually differ) and the largest \|Δ\|; a failure lists the worst cases (inputs, expected, actual, \|Δ\|). |
| `ExactModeTests` | For every reference Mamdani suite whose model is exactly integrable, evaluates the same cases with `Integration.Exact` and prints how far the tool is from the exact result. Centroids must be within two sample spacings; bisector and maxima are only reported (they jump near gaps and near-equal maxima). |
| `ExactModeBruteForceTests` | Lotfi's exact results (reference suites and `lotfi-*` exact suites, 16 evenly spread cases each) against an independent brute-force evaluator (`Harness/BruteForce.cs`: own antecedent evaluation and operator formulas, 2·10⁶ midpoint samples with compensated sums, maxima refined by bisection on the membership function). Bounds: 10⁻³ sample spacing for centroid and maxima, 0.05 spacing for the bisector; when the exact set has a segment narrower than one sample (a full-height ramp under a clip near 10⁻⁸), the bound adds that segment's mass times the shift it can cause (`SubCellAllowance`). |
| `DeviationListTests` | Every deviation entry names an existing reference suite, has a one-line reason and selects at least one value that actually differs, so stale or over-broad entries fail. The test output holds every golden file. |
| `FisExportTests` | The files in `models/written-by-lotfi/` are exactly what `FisFormat.Write` produces now for the systems of `Harness/FisExports.cs`, and every one of them has a `matlab-reads-lotfi-*` suite. |

## Lotfi golden files and the report (C#)

From the repository root:

```sh
dotnet run --project conformance/generators/Lotfi.GoldenGen -c Release -- golden       # golden/lotfi-*.json
dotnet run --project conformance/generators/Lotfi.GoldenGen -c Release -- report       # REPORT.md, README tables (about 60 s)
dotnet run --project conformance/generators/Lotfi.GoldenGen -c Release -- fis-export   # models/written-by-lotfi/*.fis
dotnet run --project conformance/generators/Lotfi.GoldenGen -c Release -- fll-write    # models/written-by-lotfi-fll/
```

- `golden` is deterministic (fixed grids, a seeded SplitMix64 generator, no environment details in the files): two
  runs write identical files.
- `report` replays every suite, the exact-mode comparison and the brute-force validation on every case
  (`--brute-force-cases n` limits it), and exits with 1 if anything fails. It also compares the `matlab-*` and
  `octave-*` goldens value by value. Its summary table sits between `conformance-summary:begin/end` markers; `report`
  copies it into `docs/conformance.md` and rewrites the shorter tables between the `conformance-summary-readme`
  markers of `README.md` and `README.pl.md`. Never edit those blocks by hand.
- `fis-export` is run by `generators/matlab_gen.py` before MATLAB reads the files; `FisExportTests` fails when the
  committed files no longer match the writer.
- `fll-write` reads every `.fll` model under `models/` (and the NPC brain of the Unity sample) with the default read
  options and writes `ToFll()`'s text; a model the C# library cannot read or write would be listed in `index.txt` as
  `excluded` with the reason (none is). The C++ tests compare the C++ writer with these files byte for byte, check that
  every model under `models/` has one, and evaluate each written model against its original bit for bit. Run it again
  after a change to the C# writer or to a model.
- `Lotfi.GoldenGen` is a separate console project (never packed). It compiles the harness of
  `tests/Lotfi.Conformance.Tests/Harness`, so the report and the tests use the same code.

## Reference tools

| Tool | Version | How |
|---|---|---|
| pyfuzzylite | 8.0.6 (FuzzyLite 8 line, not 6 - see NOTES) | `uv run`, loads the `.fll` models with `FllImporter` |
| scikit-fuzzy | 0.5.0 (numpy 2.5.5, scipy 1.18.1, networkx 3.7) | `uv run`; low-level pipeline and `skfuzzy.control` |
| MATLAB + Fuzzy Logic Toolbox | MATLAB 26.2.0.3433840 (R2026b) Update 1, toolbox 26.2, Windows | `matlab -batch` (no window); `readfis`/`evalfis` with `evalfisOptions`, `writeFIS`; needs a licence, so it runs on a developer machine and the goldens are committed |
| GNU Octave + fuzzy-logic-toolkit | Octave 11.3.0, toolkit 0.6.2 | Docker image `gnuoctave/octave@sha256:b22abbe6...`, toolkit installed from the pinned forge tarball |

MATLAB is the authority for `.fis` and `evalfis`; Octave stays as the reference that anyone can run without a licence.

## Regenerating the reference goldens

From this folder; needs `uv`, Docker Desktop running for Octave, and a licensed MATLAB with the Fuzzy Logic Toolbox
plus the .NET SDK for MATLAB:

```sh
uv run generators/make_models.py     # models/generated/*  (stdlib only)
uv run generators/fuzzylite_gen.py   # golden/fl-*.json       (pins pyfuzzylite==8.0.6, Python 3.12)
uv run generators/skfuzzy_gen.py     # golden/sk-*.json, golden/skctrl-*.json   (pins scikit-fuzzy==0.5.0, Python 3.12)
uv run generators/octave_gen.py      # golden/octave-*.json   (docker run of generators/octave_eval.m)
uv run generators/matlab_gen.py --matlab "C:/Program Files/MATLAB/R2026b/bin/matlab.exe"   # golden/matlab-*.json
```

- Run `make_models.py` first. Each script writes the tool version it ran into `reference`.
- `matlab_gen.py` (MATLAB path also from `LOTFI_MATLAB` or `PATH`) runs `Lotfi.GoldenGen fis-export`, then MATLAB in
  batch mode twice: `matlab_build.m` writes `models/written-by-matlab/*.fis` with `writeFIS`, `matlab_eval.m` reads
  every model with `readfis` and evaluates the inputs with `evalfis`. It stops when the release or toolbox is not
  R2026b / 26.2 or when `readfis` warns about a file Lotfi wrote. About 30 s.
- Two runs on the same machine give byte-identical files (verified by hashing). Last-digit differences between
  machines (libm `exp`/`cos`) are possible; the tolerances in the files are far above that.
- Nothing third-party is committed.

## Golden file additions to SPEC section 4

* `description`, `features`, `notes` - free text; `notes` records tool quirks relevant to that suite.
* Every case has `"tag"`: `grid`, `random`, `edge`, `breakpoint`, `oor` (input outside the declared range), `nofire` (no rule
  expected to fire), `error` (Octave only: the tool raised an error, `out` is `null`; this is not NaN).
* `null` in `out` is NaN: an output with `default: nan`, or 0/0 inside a weighted defuzzifier.
* `integration.kind` is `midpoint` (pyfuzzylite), `riemann` (MATLAB and Octave `evalfis`, `resolution` = `NumSamplePoints` / `num_points`), `trapezoid`
  (scikit-fuzzy) or `none` (Sugeno / Tsukamoto / membership probes). `fl-npc-brain` has per-output resolutions
  (`perOutput`, `source: model`).
* `"compare": "exact"` (skctrl suites): compare with Lotfi's exact mode; `tolerance` was derived from the measured deviation of
  the tool from an independent 400000-sample reference (the measured value is in `notes`).
* Octave bisector suites carry `outDerivedX` (see NOTES: the toolkit returns a sample index; `outDerivedX` is the matching x,
  derived by the generator, not tool output).
* Model files: the defuzzifier kind and the operators come from the model; the suite's `integration` is authoritative for the
  resolution (scikit-fuzzy and Octave suites ignore the number written in the `.fll`). `skfuzzy_gen.py` asserts that the
  model's defuzzifier is the method the tool ran (`skctrl-tipper-bisector` therefore uses
  `models/generated/skctrl_tipper.bisector.fll`).
* `lotfi-*` suites: `"integration": {"kind": "exact" | "auto" | "none"}` - read the model with `Integration.Exact` /
  `Integration.Auto` for every integral defuzzifier (the model's resolution numbers do not apply); `"toleranceMode":
  "relative"` with `"tolerance": 1e-12` means `|actual - expected| <= 1e-12 * max(1, |expected|)` (an absent
  `toleranceMode` means absolute).
* Probe models (`models/generated/probe_*.fll`, `probe_mf.fis`) are Takagi-Sugeno systems whose WeightedSum output is the
  activation degree of one rule, so a suite tests one membership function / hedge / operator. A consumer evaluates the model
  normally; for the scikit-fuzzy `sk-terms` suite the generator evaluates the skfuzzy membership function directly.

## Suites

Case counts are 80-200 each (`fl-terms-oor`: 8). Tolerances: 1e-9 for sampled integrals, 1e-12 for closed-form arithmetic.

**pyfuzzylite (`fl-*`, 39 suites)**

* `fl-defuzz-{centroid,bisector,mom,som,lom}-{100,1000}` (10; 137 cases) - Mamdani tipper (`models/tipper.fll` variants),
  all five integral defuzzifiers, explicit resolution 100 and the default (1000, written without a number); plateau ties.
* `fl-fan-default`, `fl-fan-ops-{a..g}` (8; 125) - fan controller; conjunction/disjunction/implication/aggregation combinations
  covering all 7 T-norms and Maximum, AlgebraicSum, BoundedSum, DrasticSum, EinsteinSum, HamacherSum, NilpotentMaximum,
  NormalizedSum, UnboundedSum.
* `fl-unicode` (137) - Polish identifiers (`obsługa`, `wyśmienita`, ...), rule weight.
* `fl-npc-brain` (191) - 3 inputs/3 outputs, per-output aggregation and defuzzifier (Centroid, Bisector, LargestOfMaximum),
  hedges, weights, parentheses, multiple consequents.
* `fl-default-lock` (127) - `default:` (inside range, NaN, outside range + lock-range, negative), `lock-range` on an input,
  inputs outside the range, no rule fires.
* `fl-thermostat` (165) - smooth ZShape/SShape/Sigmoid/Bell/Gaussian/PiShape/SigmoidDifference terms.
* `fl-sugeno-const`, `fl-sugeno-linear` (129, 127) - Constant and Linear terms, WeightedAverage and WeightedSum, default,
  lock-range, weights, no rule fires. `fl-sugeno-const-aggmax` is INFORMATIONAL (pyfuzzylite 8 aggregates same-term activations).
* `fl-tsukamoto-valve` (166), `fl-tsukamoto-smooth` (81) - ZShape, SShape, Ramp up/down, Sigmoid up/down, Concave; WeightedAverage.
* `fl-terms` (146), `fl-terms-oor` (8) - 34 terms covering all 18 term types of SPEC 2.2, 10 with non-default heights.
* `fl-hedges` (141) - not/very/somewhat/extremely/seldom and chains on two terms.
* `fl-logic-{minmax,algebraic,bounded,drastic,einstein,hamacher,nilpotent,min-normalizedsum,min-unboundedsum}` (9; 185) - and/or
  precedence, parentheses, chains, hedged propositions, rule weights under every norm pair.

**scikit-fuzzy (`sk-*` 11 suites, `skctrl-*` 4 suites)**

* `sk-tipper-{centroid,bisector,mom,som,lom}-301`, `sk-tipper-{centroid,bisector}-1001`, `sk-tipper-centroid-prodimp-301`,
  `sk-unicode-centroid-301`, `sk-fan-centroid-501` (137/125) - low-level pipeline from the `.fll` models: universe
  `np.linspace(min, max, N)`, `np.fmin`/multiplication implication, `np.fmax` aggregation, `skfuzzy.defuzz`.
  Crisp inputs go straight into the skfuzzy membership function. Rule weights are plain multiplication (skfuzzy has none).
* `sk-terms` (145) - the 13 term types skfuzzy implements, with FuzzyLite parameters mapped (NOTES lists the mapping).
* `skctrl-tipper-{centroid,bisector}` (125), `skctrl-tipper-gauss-{fine,coarse}` (125) - `ControlSystem` /
  `ControlSystemSimulation` built from `models/skctrl_tipper*.fll`; `compare: exact`, tolerances 1e-5, 2e-5, 5e-5, 0.2.

**MATLAB (`matlab-*`, 68 suites, generator `generators/matlab_gen.py`)** - MATLAB R2026b Update 1, Fuzzy Logic Toolbox
26.2. Mamdani suites use `"integration": {"kind": "riemann", "resolution": NumSamplePoints}`.

* Mirrors of the 22 Octave suites (same model, same inputs, plus 2-4 inputs outside the ranges): `matlab-fan-{centroid,
  bisector,mom,som,lom}-101`, `-{centroid,bisector,mom}-1001`, `matlab-fan-ops-{a..e}`, `matlab-smooth-centroid-101`,
  `matlab-sugeno-*`, `matlab-mf-probe`. REPORT.md compares them with the Octave values.
* More sampling: `matlab-fan-{som,lom}-1001`, `matlab-fan-*-11` (all five defuzzifiers, 11 points), `matlab-fan-centroid-5001`.
* MATLAB's operators: `matlab-fan-builtin-ops-{a..f}` (every AND/OR pair of min, prod, max, probor and every
  implication/aggregation pair of min, prod and max, sum, probor); `matlab-sugeno-const-wtaver-probor`.
* `matlab-mf-probe-full` (161 cases) - every input MF type with shoulders (`trimf [0 0 5]`, `trapmf [5 8 10 10]`), a
  `zmf` step, `gauss2mf` with c1 > c2, `dsigmf` with a negative slope, `pimf` with b = c, `linsmf`, `linzmf`; x from -2
  to 12 on [0, 10].
* `matlab-shoulders-*` (6) - output terms reaching the range ends, `linsmf`/`linzmf` outputs, input gaps where no rule
  fires; `matlab-hvac-*` (6) - three inputs, three outputs (ranges 0..5, 200..1800, -20..20), rules that leave
  outputs out, weight 0; `matlab-dispatch-{wtaver,wtsum}` - two-output Sugeno, offset ranges, no-fire cases.
* MATLAB to Lotfi: `matlab-written-*` (6) on `models/written-by-matlab/` (`writeFIS` output: 15 significant digits,
  every MF type, two outputs; the notes record how far `writeFIS` rounding moves MATLAB's own result).
* Lotfi to MATLAB: `matlab-reads-lotfi-*` (9) on `models/written-by-lotfi/` (Lotfi's writer, every writable term type,
  every defuzzifier, MATLAB's operators, display names with spaces, every Lotfi directive). The generator fails if
  `readfis` warns about any of them.

Operators that MATLAB does not have (the Octave toolkit's names in `fan.ops-*` and `sugeno_const.wtaver.alg`) come from
`generators/matlab/*.m`, written for the generator (FuzzyLite formulas, folded over the rows).

**Octave (`octave-*`, 22 suites)**

* `octave-fan-{centroid,bisector,mom,som,lom}-101`, `-centroid-1001`, `-bisector-1001`, `-mom-1001` (151) - `.fis` Mamdani with
  negation (negative index), don't-care (0), weights and an OR connection; all five defuzzification methods.
* `octave-fan-ops-{a..e}` (151) - And/Or/Imp/Agg method combinations (prod, algebraic_sum, bounded_*, einstein_*, hamacher_*,
  drastic_*, sum, max, min).
* `octave-smooth-centroid-101` (81) - output MFs gaussmf, gbellmf, sigmf, dsigmf, psigmf, gauss2mf, zmf, smf, pimf.
* `octave-sugeno-{const,linear}-{wtaver,wtsum}`, `octave-sugeno-const-wtaver-{min,alg,aggmax}` (122) - Sugeno constant and
  linear; a few `error` cases (no rule fires).
* `octave-mf-probe` (141) - 15 membership functions (trimf, trapmf, gaussmf, gauss2mf, gbellmf, sigmf, dsigmf, psigmf, zmf,
  smf, pimf; `linzmf`/`linsmf` do not exist in the toolkit).

**Lotfi (`lotfi-*`, 38 suites, generator `generators/Lotfi.GoldenGen`)** - written by the C# reference to pin the C++
port (`.fll` models only, since the C++ runtime reads `.fll`):

* Showcase: `lotfi-unity-npc-brain` pins the NPC brain shipped with the Unity and Unreal samples; 409 cases (7×7×7
  grid, 60 seeded random points, edges, inputs outside the ranges). The file carries `# lotfi: integration Auto` (all
  its terms are piecewise-linear, so this is exact).
  - The model stays single-sourced in the Unity package. Its path in the golden,
    `../unity/net.qorion.lotfi/Samples~/NpcBrain/Resources/npc-brain.fll`, is relative to this folder like every model
    path.
  - The C# conformance test project links the file to the same place relative to its output's `conformance/` folder.
    The C++ runner reads `<conformance folder>/<path>`, so it needs a checkout with `unity/` next to `conformance/`.
* Exact Mamdani: `lotfi-tipper-{centroid,bisector,mom,som,lom,prodimp}`, `lotfi-fan`, `lotfi-fan-ops-{a,b,c,g}`
  (AlgebraicProduct and BoundedDifference implications, BoundedSum and UnboundedSum aggregations), `lotfi-npc-brain`
  (BoundedSum + Bisector, LargestOfMaximum over Rectangles), `lotfi-default-lock`, `lotfi-unicode`, and three original
  models in `models/lotfi/`: `lotfi-product-sum` (AlgebraicProduct + UnboundedSum, the set exceeds 1),
  `lotfi-lukasiewicz` (BoundedDifference + BoundedSum, infinite shoulder, Rectangle with height, Discrete, vertical edge,
  term beyond the range, empty implied sets), `lotfi-edge-cases` (twin plateaus, bisector on a gap, cut terms, zero-area
  sets, clamped default).
* Automatic integration: `lotfi-thermostat-auto`, `lotfi-smooth-auto` (`models/lotfi/smooth_auto.fll`: every smooth
  output term type through Auto's piecewise-linear interpolants), `lotfi-fan-ops-{d,e}-auto` (operators without an
  exact form: Midpoint(1024) fallback). These pin the adaptive interpolant of SPEC §2.4 (its seeds, characteristic
  points, probe rule and limits). The header comment of `smooth_auto.fll` still describes an earlier, uniform
  interpolant.
* Weighted: `lotfi-sugeno-{const,linear}`, `lotfi-tsukamoto-{valve,smooth}`, `lotfi-tsukamoto-heights`
  (`models/lotfi/tsukamoto_heights.fll`: inverses of terms with height below 1).
* Probes: `lotfi-terms` (all term types, inputs outside the range too), `lotfi-hedges`, `lotfi-logic-*` (9 norm pairs).

The models in `models/lotfi/` are original and carry `# lotfi: integration Exact|Auto` directives, so
`FuzzySystem.Load` reproduces the golden numbers without read options.

## Deviation list (`deviations.json`)

Reference-tool behaviour that Lotfi deliberately does not reproduce is excluded value by value through this reviewed
list, never through a looser tolerance. Each entry:

```json
{ "id": "...", "suite": "<one suite>", "kind": "tool-bug | tool-error | tool-semantics",
  "tag": "error", "inputs": [[..], ..], "range": {"x": [null, 5]}, "condition": "<name>", "outputs": ["m_dsigmfbig"],
  "reason": "one-line justification" }
```

All given predicates must hold (`tag` equals; `inputs` lists exact vectors; `range` is closed per input, `null` =
unbounded; `outputs` restricts the exclusion to those outputs; at least one of tag/inputs/range/condition is required).
Conditions are computed from Lotfi's own evaluation of the case (`Harness/DeviationList.cs`):

| Condition | Meaning |
|---|---|
| `sameTermFiredTwice` | two or more fired rules conclude the same term of the output (pyfuzzylite 8 and the Octave toolkit merge them with the aggregation operator in weighted defuzzifiers) |
| `noRuleFired` | no rule concluding the output fired (combined with `tag: error` for evalfis errors) |
| `singlePropositionPartial` | a rule with a one-proposition antecedent has a degree strictly inside (0, 1) (the toolkit's `drastic_product([a])` is 0 for such `a`) |
| `skfuzzyBisectorAfterGap` | replays skfuzzy 0.5.0's bisector bookkeeping on the sampled polygon: the crossing segment follows a zero-area segment while the area before it is positive |
| `bisectorNotUnique` | half the area lies left of a zero-membership interval, so every point of it is a bisector |
| `ruleWithoutOutputFired` | a rule that does not conclude the output (`.fis` index 0) has a positive activation (MATLAB counts it in a Sugeno weighted average) |

Excluded values are still evaluated: the tests and `REPORT.md` show, per entry, how many values it excluded and how
many of those actually differ. `DeviationListTests` fails for an entry that names an unknown suite or excludes nothing
that differs. There are 22 entries (counts in `REPORT.md`).

## Not covered

* MATLAB releases other than R2026b Update 1 (toolbox 26.2), other platforms than Windows, type-2 systems and FIS
  trees.
* Octave out-of-range inputs: `evalfis` refuses them, so there are no `oor` Octave cases (the MATLAB mirrors have them).
* `.fis` shoulders written MATLAB-style (`trapmf [0 0 8 18]`) cannot be evaluated by the toolkit (it rejects
  `a == b`); the Octave models use strictly increasing parameters, the MATLAB-only models use shoulders.
* FuzzyLite 6 (C++) is not run: the only available FuzzyLite port is pyfuzzylite 8.0.6, whose numerics differ in places
  (NOTES lists the differences visible in its source).
* Not exercised by any golden file: what the tools return when every sample of a Mamdani output is 0 (Lotfi applies
  the output default), the toolkit's n-ary `drastic_sum` aggregation over more than two fired rules, pyfuzzylite's
  Tsukamoto with a zero-activation rule whose inverse diverges.
