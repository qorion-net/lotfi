# How the reference tools compute their numbers

Based on the installed sources (pyfuzzylite 8.0.6, scikit-fuzzy 0.5.0, fuzzy-logic-toolkit 0.6.2 on Octave 11.3.0) and
on experiments run with the generators. MATLAB (section 4) is described from experiments only; no MathWorks code was
read. Each statement is tagged with its evidence: **[src]** read from the source, **[run]** observed by running the
tool, **[both]**, or **[unverified]**.

## 1. pyfuzzylite 8.0.6 (suites `fl-*`)

This is the 8.x line, not FuzzyLite 6 which SPEC refers to. Differences: weighted defuzzifiers group rules by term
and use the output's aggregation operator (new in 8) **[src]**; hedges are accepted in consequents **[src]**; `Arc` and
`SemiEllipse` terms exist **[src]**. Whether the 6.x C++ library matches the rest is **[unverified]**.

### Sampling and integral defuzzifiers
* Grid: `resolution` midpoints, `x_i = min + (i + 0.5) * ((max - min) / resolution)`, `i = 0..resolution-1`; both ends are never
  sampled. Default resolution 1000 (an `.fll` `Centroid` without a number) **[both]**. Resolution 1 works (single midpoint).
* **Centroid** = `sum(x*y) / sum(y)` over the samples (no dx factor needed). All-zero set -> 0/0 = NaN -> output default **[both]**.
* **Bisector**: running cumulative sum of `y` (NaN-safe), normalised by the total; the result is the mean of the x of *all*
  samples whose `|cum/total - 0.5|` equals the minimum (exact float equality). So: no interpolation (sample-level, error up to dx);
  when the cumulative is flat across a zero-density gap that touches the half value, the sample where it reaches half and all
  samples of the gap tie, and their mean (half a sample left of the gap centre) is returned; the result depends on float
  summation order of the cumulative **[src]**. Cumulative includes the whole sample cell, i.e. the returned x is a cell
  midpoint.
* **Mean/Smallest/Largest of maxima**: candidate samples satisfy `y > 0` and `y == max(y)` (exact equality); result is the mean /
  min / max of their x. The strict `y > 0` means an all-zero set yields NaN (-> default) instead of the range mean **[both]**.
  This version has no absolute-value quirk (none in the source) **[src]**.
* Ties on plateaus come from clipping: min-implication copies the same float `alpha` into every clipped sample, so equality is
  exact; with product implication or smooth sets equality is rare and the max sample wins alone.
* Sums: the centroid uses numpy reductions (pairwise summation), the bisector `nancumsum` (sequential). Lotfi's
  `MidpointScheme` sums sequentially everywhere; on the `fl-*` suites the difference is at most 7.5e-13 **[run]**.
* Aggregated membership: `Aggregated.membership` folds `aggregation.compute(y, implication.compute(degree, term(x)))` from 0
  in rule order, zero-activation rules included (they contribute 0, the identity of every S-norm) **[src]** - the
  argument order Lotfi uses.

### Inference
* Rule activation = `weight * antecedent` (weight multiplies, any value; Lotfi limits to [0,1]). Antecedent: propositions
  with hedges applied right-to-left, `and` binds tighter than `or`, chains are left-folded, parentheses allowed **[run]**: an independent
  evaluator (`and` > `or`, left fold) matched pyfuzzylite on 25029 values over all nine norm pairs.
* Hedges: not `1-x`; very `x^2`; somewhat `sqrt(x)`; extremely `2x^2` for `x<=0.5` else `1-2(1-x)^2`; seldom `sqrt(x/2)` for
  `x<=0.5` else `1-sqrt((1-x)/2)` **[both]**.
* Norms: Hamacher product `ab/(a+b-ab)` (0 when `a+b=0`); Hamacher sum `(a+b-2ab)/(1-ab)` (1 when `ab=1`); Einstein product
  `ab/(2-(a+b-ab))`; Einstein sum `(a+b)/(1+ab)`; Drastic product `min` if `max=1` else 0; Drastic sum `max` if `min=0` else 1;
  Nilpotent min `min` if `a+b>1` else 0; Nilpotent max `max` if `a+b<1` else 1; Normalized sum `(a+b)/max(1,a+b)`; Unbounded sum
  `a+b` (can exceed 1) **[both]**.
* Mamdani: every rule appends an activated term (implication applied lazily per sample); the aggregated set is a left fold of
  the aggregation operator starting from 0 **[src]**. Rules with activation 0 are still appended **[src]** (harmless for
  Mamdani; see Tsukamoto).
* `default:` is applied when the defuzzified value is NaN; afterwards `lock-range: true` clips to the range, so a default of 150
  becomes 100 while a default of -20 without lock-range stays -20 **[run]** (`fl-default-lock`). `lock-previous` exists but
  Lotfi does not support it.
* Inputs: `lock-range: true` clips the input when it is set (x=-3 gives the same output as x=0) **[run]**; otherwise the raw value
  goes into the membership functions, which extrapolate analytically **[run]**. NaN input gives NaN output **[run]**. Linear
  terms use these (clipped) input values.
* No rule fires: every integral defuzzifier returns NaN, so the output is the default or NaN **[run]**.

### Sugeno / Tsukamoto
* The `.fll` carries all operators explicitly; there are no engine-level defaults for Sugeno (the `.fll` here uses
  AlgebraicProduct/AlgebraicSum, `implication: none`, `aggregation: none`) **[src]**.
* The weighted defuzzifier groups activated terms by term name; same-term activations are combined with the output aggregation
  (UnboundedSum, i.e. a plain sum, when `none`), then `z = term(w)` (Constant: value; Linear: `coefficients . inputs + constant`;
  either `n` or `n+1` coefficients are accepted), `WeightedAverage = sum(w z) / sum(w)` **[src]**. With `aggregation: Maximum`
  rules sharing a term are combined by max before weighting (`fl-sugeno-const-aggmax`, informational) **[both]**.
* `WeightedSum` is computed as `(sum(w z)/sum(w)) * sum(w)`, so when the total weight is 0 the result is NaN, not 0 **[both]**
  (`fl-sugeno-const` `power_sum` with nothing firing is `null`).
* Tsukamoto: chosen automatically when every term is monotonic; `z = term.tsukamoto(w)`. Because zero-activation rules are
  included, a term whose inverse diverges at 0 (Sigmoid, Concave) would give `0*inf = NaN` for the whole output **[src]**, not
  exercised: `fl-tsukamoto-smooth` keeps every activation strictly positive and below 1 for Sigmoid. ZShape, SShape and Ramp
  have finite inverses at 0 and 1 and are used in `fl-tsukamoto-valve`.

### Terms (all heights multiply the result, they do not clip)
* Triangle with `a==b` or `b==c` is a valid shoulder; 2 parameters `(l, r)` auto-fill the apex to the middle; Trapezoid with
  2 parameters auto-fills `0.2/0.8` points **[run]**.
* Ramp with `start==end` is NaN everywhere; Binary is 0 everywhere when `start==direction`; Rectangle swaps start and end **[run]**.
* Concave is a hyperbola, not 0 at the inflection: `Concave 4 8` is `(e-i)/(2e-i-x)` for `x<e`, e.g. 0.333 at x=0, 0.5 at 4, 1
  from 8 on; `Concave 6 2` is decreasing `(i-e)/(i-2e+x)` **[run]**.
* SigmoidDifference is `|a - b|` (so a negative falling slope gives an inverted bump, `sigdiff_abs` in the probe); SigmoidProduct
  `a*b`; GaussianProduct uses the left Gaussian for `x < meanA`, the right for `x > meanB`, 1 between; PiShape = SShape *
  ZShape; Cosine is 0 outside `[c-w/2, c+w/2]`; Spike `exp(-|10/w (x-c)|)` **[src]**.
* **Discrete** uses `numpy.interp`: outside its x-range it returns the end values (0.2 at x=-1 in the probe) instead of 0, and it
  assumes sorted x (unsorted points give garbage, not an error) **[run]**. Suite `fl-terms-oor` isolates this.
* Names: `Op.as_identifier` keeps Unicode letters/digits, so `obsługa` survives **[run]**.
* Constants have no rounding: the `.fll` text is parsed with Python `float`; the generators write `.fll` numbers with up to 3
  decimals only for readability, all values are exactly representable parse results.

## 2. scikit-fuzzy 0.5.0 (`sk-*`, `skctrl-*`)

### `skfuzzy.defuzz(x, mfx, mode)` [both]
* The universe is whatever the caller passes; the generators use `np.linspace(min, max, N)` (both ends included). Treated as a
  polygon through the N points (trapezoid scheme), no midpoint offset.
* **centroid**: per segment exact area and moment of a linear piece (cases rectangle / triangle / trapezoid), summed; denominator
  `max(total_area, eps)`. Exact for the polygon, so it equals SPEC `Integration.Trapezoid(N)`. If `sum(mfx) == 0` it raises
  `EmptyMembershipError` (reported as `null` here).
* **bisector**: accumulates the same segment areas (segments with zero area are skipped and keep accumulated value 0), takes the
  first segment whose accumulated area is >= half the total, and solves the quadratic in that segment (rectangle: linear). So
  it is exact for the polygon, and on a zero-density gap it returns the start of the first segment that reaches half. Same
  EmptyMembershipError rule. Plateau `[0,0,.5,.5,.5,0,...]` on 0..10 gives 3.0 **[run]**.
* **bisector bug**: the area to the left of the crossing segment is read from that table (`accum_area[index - 1]`), which
  holds 0 when the previous segment was skipped. When the crossing segment directly follows a zero-membership gap the
  whole half area is therefore solved inside that one segment and the result lands far to the right, e.g. tipper
  `(service 0, food 10)`: cheap and generous both at 1, symmetric about 12.5, the half area ends at the gap [10, 15]; rounding
  makes the generous side the crossing segment and skfuzzy returns 15 + sqrt(50) = 22.07 **[src+run]** (`sk-tipper-bisector-*`,
  5 cases each, excluded by `deviations.json`). Lotfi's `TrapezoidScheme` uses the same segment formulas and selection
  with the true area.
* Universe: numpy 2 `linspace(start, stop, n)` is `arange(n) * ((stop - start)/(n - 1)) + start` with the last element set
  to `stop` **[src]**; Lotfi's `TrapezoidScheme` grid is the same expression, and on the `sk-*` bisector suites Lotfi's
  results are bit-identical **[run]**.
* **mom / som / lom**: mean / min / max of `x[mfx == mfx.max()]` (exact equality, no `> 0` test): an all-zero set returns the range
  mean / min / max (5 / 0 / 10 on 0..10) instead of an error **[run]**. Mean is over sample points, not weighted by interval.
* A single-point universe returns its point (centroid divides by `max(m, eps)`).

### Low-level pipeline (`sk-*`)
`np.fmin(alpha, mf)` (or `alpha*mf`), `np.fmax` aggregation; the generator multiplies rule weights (skfuzzy has no weights).
Membership functions evaluated directly at crisp inputs, out-of-range inputs unrestricted. Mapping from FuzzyLite parameters:
Bell(c,w,s) -> `gbellmf(x, w, s, c)`; Sigmoid(inflection, slope) -> `sigmf(x, inflection, slope)`; SigmoidDifference(l, r, f, rt)
-> `dsigmf(x, l, r, rt, f)` (plain difference, no abs/clamp); SigmoidProduct likewise `psigmf`; GaussianProduct -> `gauss2mf`;
Triangle/Trapezoid/ZShape/SShape/PiShape/Gaussian map in order. For the parameters used the values agree with pyfuzzylite
to 1.1e-16 over 81 grid points plus an out-of-range point **[run]**, including `trimf [0 0 5]` shoulders. Not available in
skfuzzy: Ramp, Rectangle, Cosine, Concave, Spike, Binary, Discrete, heights, hedges.

### `skfuzzy.control` (`skctrl-*`)
* Inputs: set values are clipped to the input universe (`clip_to_bounds=True`) **[both]**; memberships come from
  `np.interp` on the universe (`interp_membership`), so non-linear terms carry an interpolation error and piecewise-linear terms
  with grid-aligned break points are exact.
* Output: for each consequent term the universe is enlarged with the x where the term crosses the activation level; each term's
  clipped set is evaluated on the union grid and combined with max; then `defuzz` (default centroid). Intersections *between*
  different terms are not added, so the result has O(dx^2) error against the true exact centroid. Measured on the tipper with
  dx=0.01: up to 3.5e-6 (centroid) and 6.1e-6 (bisector) for piecewise-linear inputs, 1.6e-5 with Gaussian food terms, 7.2e-2 on
  a 0.5 grid; the golden tolerances come from these numbers **[run]**.
* No rule fires for an output: `compute()` with the default lenient mode silently omits the output key (empty dict) **[run]**; not
  used in goldens.
* mom/som/lom in `control` would average over the non-uniform upsampled points, which is why only centroid and bisector are
  published as `compare: exact` suites **[src]**.

## 3. Octave 11.3.0 + fuzzy-logic-toolkit 0.6.2 (`octave-*`)

### Reading
* `readfis` is line based; names are read with `%s`, so **no spaces in names**; MF lines are split on `= ' : , [ ] space`; MF
  parameters parsed as doubles; rule line `a b, c (w) : k` (`k` 1 = and, 2 = or) **[src]**. Rule antecedent index 0 = don't care,
  negative = NOT (`1 - mu`, also applied to Mamdani consequents), a fraction encodes a power hedge (`mu^(10*frac)`-style) -
  not used **[src]**.
* The toolkit's MF validation rejects `a == b` in `trimf`, `trapmf`, `pimf`, `smf`, `zmf`: `trapmf [0 0 8 18]` raises "second
  argument must be a parameter vector" **[run]**. MATLAB accepts shoulders (section 4, `matlab-mf-probe-full`).
* Supported MFs: trimf trapmf gaussmf (params `[sigma c]`) gauss2mf (`[s1 c1 s2 c2]`) gbellmf (`[a b c]`) sigmf (`[a c]`)
  dsigmf psigmf zmf smf pimf constant linear. No linzmf/linsmf **[src]**. All values agree with FuzzyLite's functions (probe vs
  pyfuzzylite max diff 1.1e-16) except `dsigmf`, which clamps `f1 - f2` to [0,1] whereas FuzzyLite's SigmoidDifference takes the
  absolute value **[run]**.
* Defaults of `newfis`: mamdani `min/max/min/max/centroid`; sugeno `min/max/min/max` with defuzz `centroid` and agg `max`
  (not MATLAB's prod/probor/wtaver) **[run]**. `probor` is not implemented (falls through to `str2func`), unverified at runtime.

### evalfis
* **Inputs outside the declared range make `evalfis` fail** ("1st argument must be a matrix of input values") **[run]**; there is no
  clamping. Hence no `oor` cases.
* Firing strength: all non-zero antecedent entries are reduced with the rule's single connective (`min/prod/sum` by name, or a
  toolkit function such as `algebraic_sum`, `bounded_difference`, `einstein_product`, `hamacher_*`, `drastic_*`), times the weight
  **[src]**. A rule with strength exactly 0 is skipped **[src]**.
* Mamdani: for every rule and output the MF is evaluated on `linspace(min, max, num_points)` (both ends included; default
  `num_points` = 101; this is SPEC `Integration.Riemann`), combined with the strength by `min`, `prod` (or a named function of two
  arguments), then aggregated across rules by calling the aggregation function on the rule matrix (`max`, `sum`, toolkit
  functions such as `algebraic_sum`, `bounded_sum`, `einstein_sum` all worked) **[both]**.
* **centroid** = `sum(x*y)/sum(y)` (no trapezoid correction) **[both]**; all zero -> NaN.
* **bisector returns the 1-based sample INDEX, not x** (e.g. 47 where x ~ 46.5): the routine binary-searches the index whose
  trapezoid area to its left (right part zeroed) crosses half the total and returns that index **[both]** (the golden files
  keep the raw value and add `outDerivedX = min + (index-1)*dx`). With nothing firing it returns `num_points`.
  Precisely: `A(m) = trapz(x, y .* [ones(1,m) zeros(1,n-m)])` (so the left area includes the half-triangle from sample
  `m` down to 0 at `m+1`), half = `trapz(x, y)/2`; the search keeps `A(lower) <= half < A(upper)` with
  `midpoint = round((lower+upper)/2)` and never probes index 1, so it returns the smallest `m >= 2` with `A(m) > half`
  (strict) **[src]**. Lotfi's `RiemannScheme` uses that criterion with Octave's summation order and returns `x(m)`.
* **Grid**: Octave 11 `linspace` is built symmetrically from both ends - `x1 + i*delta` for the first half,
  `x2 - i*delta` for the second, the middle `(x1+x2)/2` for odd `n` - so `linspace(0,100,1001)` differs from
  `x1 + (0:n-1)*delta` in 235 elements (last bits) **[run]**. `sum` is a sequential loop (`sum([1e16 1 1 1 1 -1e16]) = 0`)
  and `trapz(x,y) = 0.5*sum(diff(x).*(y(1:end-1)+y(2:end)))` **[run]**. Lotfi's `RiemannScheme` builds the same grid.
* Aggregation works on a `num_points x num_rules` matrix (zero columns for rules that did not fire) passed transposed to
  the AggMethod function, which reduces each column **[src]**; that is why single-rule systems collapse (a 1-row matrix
  is reduced along the row). The toolkit's n-ary functions are not always the fold of the binary operator:
  `drastic_sum` of a column is `max` when any entry is 0, else 1 (a fold over three positive entries gives 1, the
  column rule with a zero entry gives the max) - not exercised by any golden file **[src]**.
* **One-proposition antecedents**: the firing strength applies the connective to the vector of the rule's non-zero
  antecedent memberships even when it has one element. For the AND methods of the fan suites (`min`, `prod`,
  `bounded_difference`, `einstein_product`, `hamacher_product`) that returns the element **[run]** (`octave-fan-*` rule 5,
  `0 2, 3 (0.5) : 1`, agrees with Lotfi), but `drastic_product([a])` is 0 unless `a == 1` **[src+run]**: in
  `octave-fan-ops-e` rule 5 contributes nothing for 40 < humidity < 70 (34 of 151 cases differ; excluded by
  `deviations.json`). `drastic_sum([a])` is 1 unless `a == 0` **[src]**, not exercised; the one-element results of the
  other OR functions were not checked.
* `dsigmf` is `max(0, min(1, f1 - f2))` **[src]**.
* **mom** = mean of x where `y == max(y)` (exact equality, so with nothing firing it is the range midpoint, 50 on 0..100); **som**
  / **lom** = min / max of those x (NaN masking). With nothing firing: som = range min, lom = range max **[run]**.
* **Single-rule Mamdani systems are broken**: the aggregation collapses to a scalar, so centroid/mom return 50, som 0, lom 100
  for 0..100 **[run]**. Avoid single-rule models.
* Sugeno: rule output = (location, firing strength); location is the constant or `params . [inputs 1]` (linear needs exactly
  `n+1` parameters, `plane_c` in the fixtures therefore has an explicit 0 constant); equal locations are merged with the AggMethod
  (`sum` adds; otherwise the named function, e.g. `max`); zero-height entries are dropped; `wtaver = sum(x y)/sum(y)`,
  `wtsum = sum(x y)`. With **no rule firing evalfis raises an error** (empty aggregated set) instead of returning NaN **[run]** -
  those cases are tagged `error`.
* Precision: `%.17g` output; the toolkit works in doubles, constants are parsed with `%f`.

## 4. MATLAB R2026b Update 1 + Fuzzy Logic Toolbox 26.2 (`matlab-*`)

Observed with `matlab -batch` on the repository's models and on probes written for this purpose (models, input sets and
custom functions are ours; no MathWorks file was copied or read). Everything here is **[run]**.

### Reading and writing
* `readfis` reads every repository `.fis` model (`Version=2.0`) without a warning. A method name it does not know must
  be a function on the MATLAB path: the Octave toolkit's `algebraic_sum`, `bounded_difference`, `einstein_*`,
  `hamacher_*`, `drastic_*` fail with "Unable to find OR function ...". `generators/matlab/*.m` provides them (FuzzyLite
  formulas, folded over the rows), so the suites on those models test MATLAB's calling convention, not MathWorks formulas.
* A Sugeno file with `ImpMethod` other than `prod` or `AggMethod` other than `sum`: `readfis` warns ("Implication method
  must be 'prod' and aggregation method must be 'sum' for a Sugeno FIS") and uses `prod` and `sum`. `sugfis` refuses
  another implication outright.
* `readfis` accepts names that are not MATLAB identifiers (`room temp`, `obsługa`, `end`, `_x`) without a warning;
  `mamfis`/`addInput` reject them, so `writeFIS` never writes them. `%` comment lines inside sections (Lotfi's
  directives) are ignored without a warning.
* `writeFIS` writes `Version=2.0`, the file name as `Name`, and numbers with 15 significant digits (`1/3` becomes
  `0.333333333333333`, a weight of 0.123456789012345678 becomes `0.123456789012346`). On the `models/written-by-matlab`
  systems, evaluating the system in memory and after `writeFIS`/`readfis` differs by up to 1e-13 for centroids and
  weighted outputs; one bisector value moves by a whole sample (0.02 on [-1, 1]) because the rounding moves the
  half-area point past a sample. The golden values come from the file, which is what Lotfi reads.
* Type-2 systems (`mamfistype2`, `sugfistype2`) are written with `Type='mamdani'` or `'sugeno'`, `Version=3.0`, an extra
  `TypeReductionMethod='karnikmendel'` in `[System]`, and every MF as `'a':'trimf',[0 0.5 1],[1],[0.2 0.2]` (the lower
  function's scale and lag after the parameters).

### Membership functions
* `trimf` and `trapmf` compute their slopes as `(x - a)*(1/(b - a))` and `(d - x)*(1/(d - c))`: of 200,000 random
  `trapmf` cases, every one on a slope agrees bit for bit with that form, and 18 % differ in the last bit from the
  quotients FuzzyLite and Lotfi use; every `trimf` slope case agrees with the reciprocal form as well.
  `trapmf(12, [-5 0 8 18])` is 0.6000000000000001; the quotient gives 0.6. Where a clip level meets a membership value
  exactly, MATLAB's sample can fall one ulp below the plateau (`matlab-fan-{som,lom}-*` at (12, 100); deviations
  `matlab-trapmf-rounding-*`).
* Shoulders work: `trimf(0, [0 0 5])` = 1; `trapmf [5 5 8 10]` is 0 at 4.99 and 1 at 5.
* `dsigmf` is `|f1 - f2|` (`dsigmf(0, [3 2 -3 8])` = 0.9975; Octave clamps to 0).
* `smf`, `zmf`, `linsmf` with `a = b`, and `smf` with `a > b`, are steps at `(a + b)/2` that take the value 1 (smf) or
  keep 1 (zmf) at the step. Lotfi rejects `smf`/`pimf`/`linsmf`/`linzmf` with `a >= b` and `zmf` with `a > b`; `zmf`
  with `a = b` (`zmf_step` in the probe) agrees.
* `gauss2mf` with `c1 > c2` is the product of the two one-sided Gaussians (peak below 1).
* Every input MF type, shoulders and steps included, agrees with Lotfi to 2.2e-16 on `matlab-mf-probe-full`, also for x
  outside the range.

### evalfis
* **Inputs outside the range are evaluated as given** (a warning, switched off in the generator with
  `OutOfRangeInputValueMessage 'none'`): membership functions and linear Sugeno terms see the raw value. The fan at
  humidity -10 gives 35.77, at 0 18.33; Sugeno linear at error -12 gives 3.6, at -10 0.
* No rule fires for an output: the middle of the output range, for Mamdani and Sugeno (a warning). A Mamdani output whose
  samples are all 0 although a rule fired: also the middle (seen with `NumSamplePoints` 2; no golden case).
* A rule's AND/OR method receives one degree per input as a column; an input with index 0 contributes 1 to an AND rule
  and 0 to an OR rule (seen by logging custom functions). NOT is `1 - mu`; the weight multiplies.
* Mamdani: the implication method is called for every rule, also with firing strength 0, with two 101-by-1 arrays
  (membership, strength); the aggregation method receives the rule-by-sample matrix (6-by-101 for the fan) and reduces
  its rows; `probor` of a row vector returns it unchanged. A rule that leaves an output out contributes zeros to it.
  Single-rule systems work (the Octave toolkit's collapse does not occur).
* **Sugeno**: `z` is the constant or `p . [inputs 1]`; `wtaver = sum(w z) / sum(w)`, `wtsum = sum(w z)` over **every
  fired rule, including rules that leave the output out (index 0), which count with z = 0**. Two outputs a and b, rule 1
  concludes a = 10 only, rule 2 b = 20 only, strengths 1 and 0.5: MATLAB gives a = 6.67 and b = 6.67 (Lotfi: 10 and 20).
  With wtsum, an output that only such rules reach gets 0 instead of the middle of its range. Lotfi does not reproduce
  this (deviations `matlab-sugeno-rule-without-output-*`). Equal output locations are not merged (no AggMethod).
* **Grid**: `x_i = min + (i*(max - min))/(n - 1)`, `i = 0 .. n - 1`, for every range. The last point is not forced to
  `max` (`[-10, 7.3]` ends at 7.3000000000000007) and symmetric ranges get no special form: MATLAB's own `linspace`
  gives -57.599999999999994 at `i = 2` on `[-60, 60]`, `evalfis` -57.600000000000001. Read back exactly through an output
  MF equal to x (`linsmf [0 1]` on ranges inside [0, 1]) and through `som` of a narrow plateau around each grid point.
* `NumSamplePoints`: every tried value from 2 up is accepted.
* centroid = `sum(x mu) / sum(mu)`; the last bits can differ from `defuzz` (MATLAB's `sum` is not a sequential loop from
  16 elements on; `cumsum` is).
* **bisector** = x of the first sample at which the running sum of mu reaches half of `sum(mu)` (`>=`): `defuzz(1:4,
  [1 2 3 4])` = 3 and `defuzz(1:4, [1 0 0 1])` = 1 (Octave: 4); `evalfis` agreed with `defuzz` on every probe. When half
  the area ends exactly before a gap, this is the last sample before the gap.
* mom = mean x of the samples equal to the maximum. **som / lom = of those samples, the one with the smallest / largest
  |x|**, ties to the first in x order: maxima at -20 and 0 give som 0; a plateau from -20 to 9.2 gives lom -20; maxima
  at -5 and 5 give som -5 and lom -5. On ranges without negative values this is the smallest / largest x.

### MATLAB against the Octave toolkit
On the 22 Octave suites (same models, same inputs) the two tools agree on 4,860 of 5,013 shared values within the
suites' tolerances (REPORT.md lists them per suite). The rest:
* 25 values: Octave raises an error when no Sugeno rule fires; MATLAB returns the middle of the range (as Lotfi).
* 67 (`octave-mf-probe`, `dsigmfbig`): Octave clamps `dsigmf`, MATLAB takes `|f1 - f2|` (as Lotfi).
* 34 (`octave-fan-ops-e`): Octave's `drastic_product` of a one-proposition rule is 0 below 1; MATLAB passes the unused
  input as 1, and the generator's `drastic_product` then returns the degree (as Lotfi).
* 25 (`octave-sugeno-const-wtaver-aggmax`): Octave merges equal locations with max; MATLAB ignores the AggMethod (as
  Lotfi).
* 2 (fan som/lom at (12, 100)): last-bit rounding of `trapmf` (MATLAB alone; Octave agrees with Lotfi).

The bisector rules differ (strict `>` on `trapz` areas against `>=` on plain sums) but pick the same sample on every
shared fan case. On the MATLAB-only models they do not: with the Octave rule, Lotfi's previous `Riemann` scheme missed
1 to 199 values per MATLAB bisector suite (199 of 513 in `matlab-hvac-bisector-1001`).

## 5. Cross-tool summary for aligning Lotfi

| Topic | pyfuzzylite | scikit-fuzzy | MATLAB R2026b | Octave toolkit |
|---|---|---|---|---|
| Grid | midpoints, `n` points | `linspace`, `N` points | `min + i*span/(n-1)`, `NumSamplePoints` (101) | symmetric `linspace`, `num_points` (101) |
| Centroid | `sum(xy)/sum(y)` | exact polygon | `sum(xy)/sum(y)` | `sum(xy)/sum(y)` |
| Bisector | nearest cumulative to half, ties averaged | exact polygon, first segment reaching half (area-table bug after gaps) | first sample whose running sum reaches half | smallest index with masked `trapz` > half; returns the index (bug) |
| SOM/LOM | smallest/largest x | smallest/largest x | smallest/largest \|x\| | smallest/largest x |
| MOM/SOM/LOM, nothing fires | NaN | range mean/min/max | range middle | range mean/min/max |
| Centroid, nothing fires | NaN | exception | range middle | NaN |
| Input out of range | analytic extrapolation or clip with lock-range | none / clipped in `control` | evaluated as given | error |
| Sugeno, nothing fires | NaN (-> default) | n/a | range middle | error |
| Sugeno, rule without this output | not counted | n/a | counted with z = 0 | not counted |
| `and`/`or` per rule | tree, and > or | tree | one connective for the whole rule | one connective for the whole rule |
