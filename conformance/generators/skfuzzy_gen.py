# /// script
# requires-python = ">=3.12,<3.13"
# dependencies = ["scikit-fuzzy==0.5.0", "numpy==2.5.5", "scipy==1.18.1", "networkx==3.7", "packaging"]
# ///
"""Golden files from scikit-fuzzy 0.5.0.

Run (from the conformance folder):   uv run generators/skfuzzy_gen.py

Two families:

(a) "sk-*" suites - the low-level pipeline, driven from the shared .fll models through the small reader in
    fll_model.py: membership arrays on np.linspace(min, max, N), clipping with np.fmin (or multiplication for the
    AlgebraicProduct implication), np.fmax aggregation and skfuzzy.defuzz(...) in one of its five modes. Crisp
    inputs are fuzzified by calling the skfuzzy membership function directly on the crisp value (no universe
    interpolation). Rule weights are applied as plain multiplication because skfuzzy has no weight concept.
(b) "skctrl-*" suites - skfuzzy.control (ControlSystem / ControlSystemSimulation). That machinery fuzzifies inputs by
    linear interpolation on the input universe and upsamples the output universe with the clip/crossing points, so for
    piecewise-linear terms it is exact. Meant to be compared with Lotfi's EXACT mode ("compare": "exact").
"""
from __future__ import annotations

import sys
from importlib import metadata
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))

import skfuzzy as fuzz  # noqa: E402
from skfuzzy import control as ctrl  # noqa: E402
from skfuzzy.defuzzify.exceptions import EmptyMembershipError  # noqa: E402

from common import GOLDEN, ROOT, linspace, make_inputs, write_golden  # noqa: E402
from fll_model import Model, Operator, Proposition, Term, read_fll  # noqa: E402
from make_models import DEFUZZ_KINDS, SKFUZZY_TERMS  # noqa: E402

TOOL = {
    "tool": "scikit-fuzzy",
    "version": metadata.version("scikit-fuzzy"),
    "generator": "generators/skfuzzy_gen.py",
    "environment": f"CPython {sys.version_info.major}.{sys.version_info.minor}, numpy {np.__version__}, "
                   f"scipy {metadata.version('scipy')}, networkx {metadata.version('networkx')}",
}
MODE = {"Centroid": "centroid", "Bisector": "bisector", "MeanOfMaximum": "mom",
        "SmallestOfMaximum": "som", "LargestOfMaximum": "lom"}


# --------------------------------------------------------------------------------------- term mapping
def sk_mf(term: Term, x: np.ndarray) -> np.ndarray:
    """Evaluate a FuzzyLite term with the corresponding scikit-fuzzy membership function (x is a 1-D array)."""
    p = term.params
    if len(p) != {"Triangle": 3, "Trapezoid": 4, "Gaussian": 2, "GaussianProduct": 4, "Bell": 3, "Sigmoid": 2,
                  "SigmoidDifference": 4, "SigmoidProduct": 4, "ZShape": 2, "SShape": 2, "PiShape": 4}.get(term.kind, -1):
        raise ValueError(f"unsupported term for scikit-fuzzy (or has a height): {term.kind} {p}")
    k = term.kind
    if k == "Triangle":
        return fuzz.trimf(x, p)
    if k == "Trapezoid":
        return fuzz.trapmf(x, p)
    if k == "Gaussian":
        return fuzz.gaussmf(x, p[0], p[1])
    if k == "GaussianProduct":
        return fuzz.gauss2mf(x, p[0], p[1], p[2], p[3])
    if k == "Bell":  # FuzzyLite (center, width, slope) -> skfuzzy gbellmf(x, a=width, b=slope, c=center)
        return fuzz.gbellmf(x, p[1], p[2], p[0])
    if k == "Sigmoid":  # FuzzyLite (inflection, slope) -> skfuzzy sigmf(x, b=inflection, c=slope)
        return fuzz.sigmf(x, p[0], p[1])
    if k == "SigmoidDifference":  # (left, rising, falling, right) -> dsigmf(x, b1, c1, b2, c2)
        return fuzz.dsigmf(x, p[0], p[1], p[3], p[2])
    if k == "SigmoidProduct":
        return fuzz.psigmf(x, p[0], p[1], p[3], p[2])
    if k == "ZShape":
        return fuzz.zmf(x, p[0], p[1])
    if k == "SShape":
        return fuzz.smf(x, p[0], p[1])
    if k == "PiShape":
        return fuzz.pimf(x, p[0], p[1], p[2], p[3])
    raise ValueError(f"no scikit-fuzzy mapping for {k}")


def degree(node, model: Model, inputs: dict[str, float]) -> float:
    if isinstance(node, Proposition):
        if node.hedges:
            raise ValueError("hedges are not part of scikit-fuzzy")
        term = model.input(node.variable).term(node.term)
        return float(sk_mf(term, np.array([inputs[node.variable]]))[0])
    left, right = degree(node.left, model, inputs), degree(node.right, model, inputs)
    return float(np.fmin(left, right) if node.op == "and" else np.fmax(left, right))


# -------------------------------------------------------------------------------- (a) low-level pipeline
def lowlevel_eval(model: Model, n_points: int, vec: list[float]) -> list[float | None]:
    inputs = {v.name: x for v, x in zip(model.inputs, vec)}
    activations = [r.weight * degree(r.antecedent, model, inputs) for r in model.rules]
    out: list[float | None] = []
    for ov in model.outputs:
        universe = np.linspace(ov.lo, ov.hi, n_points)
        aggregated = np.zeros_like(universe)
        for rule, alpha in zip(model.rules, activations):
            for c in rule.consequents:
                if c.variable != ov.name:
                    continue
                mf = sk_mf(ov.term(c.term), universe)
                implied = alpha * mf if model.implication == "AlgebraicProduct" else np.fmin(alpha, mf)
                aggregated = np.fmax(aggregated, implied)
        try:
            out.append(float(fuzz.defuzz(universe, aggregated, MODE[ov.defuzzifier])))
        except EmptyMembershipError:
            out.append(None)
    return out


def check_lowlevel_model(model: Model) -> None:
    assert model.conjunction == "Minimum" and model.disjunction == "Maximum", model.name
    assert model.implication in ("Minimum", "AlgebraicProduct"), model.name
    assert all(o.aggregation == "Maximum" for o in model.outputs), model.name


def lowlevel_suite(suite: str, model_path: str, n_points: int, description: str, features: list[str],
                   extra=None, notes=None, tolerance: float = 1e-9) -> None:
    model = read_fll(ROOT / model_path)
    check_lowlevel_model(model)
    inputs = make_inputs([(v.lo, v.hi) for v in model.inputs], suite, grid=9, n_random=40, extra=extra)
    cases = [(tag, vec, lowlevel_eval(model, n_points, vec)) for tag, vec in inputs]
    header = {
        "reference": TOOL,
        "model": {"path": model_path, "format": "fll"},
        "integration": {"kind": "trapezoid", "resolution": n_points},
        "tolerance": tolerance,
        "description": description,
        "features": features,
        "notes": [
            f"Output universe = np.linspace(min, max, {n_points}); the defuzzifier kind comes from the model file, "
            "its resolution number is ignored (the integration field above wins).",
            *(notes or []),
        ],
    }
    write_golden(suite, header, [v.name for v in model.inputs], [v.name for v in model.outputs], cases)
    print(f"{suite}: {len(cases)} cases")


def terms_suite() -> None:
    suite = "sk-terms"
    path = "models/generated/probe_terms_sk.fll"
    model = read_fll(ROOT / path)
    xs = [v for v in linspace(0, 10, 81)]
    xs_tag = [("grid", [v]) for v in xs]
    xs_tag += [t for t in make_inputs([(0, 10)], suite, grid=2, n_random=60, oor=False, edges=False) if t[0] == "random"]
    xs_tag += [("oor", [v]) for v in (-5, -0.5, 10.5, 15)]
    arr = np.array([v[0] for _, v in xs_tag])
    columns = []
    for out in model.outputs:
        term = model.input("x").term(out.name[2:])
        columns.append(sk_mf(term, arr))
    cases = [(tag, vec, [float(col[i]) for col in columns]) for i, (tag, vec) in enumerate(xs_tag)]
    header = {
        "reference": TOOL,
        "model": {"path": path, "format": "fll"},
        "integration": {"kind": "none", "resolution": 0},
        "tolerance": 1e-12,
        "description": "Membership probe: m_<term> = value of the scikit-fuzzy membership function with the "
                       "FuzzyLite parameters mapped as documented in NOTES.md (the probe model's rules make m_<term> the "
                       "degree of <term>).",
        "features": ["membership-functions", "skfuzzy-parameter-mapping"],
        "notes": ["Values are skfuzzy.<mf>(x, ...) evaluated directly; where skfuzzy and FuzzyLite define a function "
                  "differently the tolerance is expected to be exceeded - see NOTES.md for the known differences."],
    }
    write_golden(suite, header, ["x"], [o.name for o in model.outputs], cases)
    print(f"{suite}: {len(cases)} cases")


# ------------------------------------------------------------------------------------ (b) skfuzzy.control
def build_control(model: Model, n_in: int, n_out: int, method: str):
    antecedents, consequents = {}, {}
    for v in model.inputs:
        universe = np.linspace(v.lo, v.hi, n_in)
        a = ctrl.Antecedent(universe, v.name)
        for t in v.terms:
            a[t.name] = sk_mf(t, universe)
        antecedents[v.name] = a
    for v in model.outputs:
        universe = np.linspace(v.lo, v.hi, n_out)
        c = ctrl.Consequent(universe, v.name, defuzzify_method=method)
        for t in v.terms:
            c[t.name] = sk_mf(t, universe)
        consequents[v.name] = c

    def expr(node):
        if isinstance(node, Proposition):
            return antecedents[node.variable][node.term]
        left, right = expr(node.left), expr(node.right)
        return (left & right) if node.op == "and" else (left | right)

    rules = []
    for r in model.rules:
        assert r.weight == 1.0 and len(r.consequents) == 1
        c = r.consequents[0]
        rules.append(ctrl.Rule(expr(r.antecedent), consequents[c.variable][c.term]))
    return ctrl.ControlSystemSimulation(ctrl.ControlSystem(rules), cache=False)


def exact_reference(model: Model, vec: list[float], n: int = 400_000) -> tuple[np.ndarray, np.ndarray]:
    """Independent high-resolution midpoint samples (aggregated set, x) of the Mamdani min/max system (single output)."""
    inputs = {v.name: min(max(x, v.lo), v.hi) for v, x in zip(model.inputs, vec)}
    ov = model.outputs[0]
    x = ov.lo + (np.arange(n) + 0.5) * ((ov.hi - ov.lo) / n)
    agg = np.zeros(n)
    for r in model.rules:
        alpha = degree(r.antecedent, model, inputs)
        agg = np.fmax(agg, np.fmin(alpha, sk_mf(ov.term(r.consequents[0].term), x)))
    return agg, x


def control_suite(suite: str, model_path: str, n_in: int, n_out: int, method: str, tolerance: float,
                  description: str, features: list[str], notes: list[str]) -> None:
    model = read_fll(ROOT / model_path)
    # Consumers take the defuzzifier kind from the model file, so it must be the method the tool runs.
    assert all(MODE[o.defuzzifier] == method for o in model.outputs), f"{suite}: {model_path} does not use '{method}'"
    sim = build_control(model, n_in, n_out, method)
    inputs = make_inputs([(v.lo, v.hi) for v in model.inputs], suite, grid=9, n_random=40)
    cases = []
    worst = 0.0
    for tag, vec in inputs:
        for v, x in zip(model.inputs, vec):
            sim.input[v.name] = x
        sim.compute()
        value = float(sim.output[model.outputs[0].name])
        agg, xs = exact_reference(model, vec)
        if method == "centroid":
            ref = float((xs * agg).sum() / agg.sum())
        else:
            dx = xs[1] - xs[0]
            cum = np.concatenate(([0.0], np.cumsum(agg) * dx))  # area up to each cell edge
            i = int(np.searchsorted(cum, cum[-1] / 2)) - 1
            ref = float(xs[i] - 0.5 * dx + (cum[-1] / 2 - cum[i]) / agg[i])
        worst = max(worst, abs(value - ref))
        cases.append((tag, vec, [value]))
    assert worst < tolerance, f"{suite}: measured deviation {worst} exceeds tolerance {tolerance}"
    notes = notes + [f"Measured maximum deviation from an independent 400000-sample midpoint {method}: {worst:.3e}; "
                     f"tolerance = {tolerance:g}."]
    header = {
        "reference": TOOL,
        "model": {"path": model_path, "format": "fll"},
        "integration": {"kind": "trapezoid", "resolution": n_out,
                        "adaptive": "output universe is upsampled with the clip/crossing points before defuzz()"},
        "compare": "exact",
        "tolerance": tolerance,
        "description": description,
        "features": features,
        "notes": notes,
    }
    write_golden(suite, header, [v.name for v in model.inputs], [v.name for v in model.outputs], cases)
    print(f"{suite}: {len(cases)} cases, worst deviation {worst:.3e}")


def main() -> None:
    GOLDEN.mkdir(exist_ok=True)
    bp = [("breakpoint", [s, f]) for s in (0, 2, 4, 5, 6, 8, 10) for f in (0, 5, 10)]

    # (a) low-level pipeline -------------------------------------------------------------------------------
    for kind, fll in DEFUZZ_KINDS.items():
        lowlevel_suite(
            f"sk-tipper-{kind}-301", f"models/generated/tipper.{kind}-1000.fll", 301,
            f"skfuzzy.defuzz mode '{MODE[fll]}' on np.linspace(0, 25, 301); np.fmin clipping, np.fmax aggregation.",
            ["mamdani", MODE[fll], "trapezoid-integration", "plateau-ties"], extra=bp)
    for kind in ("centroid", "bisector"):
        lowlevel_suite(
            f"sk-tipper-{kind}-1001", f"models/generated/tipper.{kind}-1000.fll", 1001,
            f"skfuzzy.defuzz '{kind}' on 1001 samples.", ["mamdani", kind, "trapezoid-integration"], extra=bp)
    lowlevel_suite(
        "sk-tipper-centroid-prodimp-301", "models/generated/tipper.centroid-1000.prodimp.fll", 301,
        "Implication by multiplication (activation * membership) instead of clipping.",
        ["mamdani", "centroid", "product-implication"], extra=bp)
    lowlevel_suite(
        "sk-unicode-centroid-301", "models/restauracja.fll", 301,
        "Polish identifiers; one rule weighted 0.7 (applied as multiplication by the generator).",
        ["mamdani", "centroid", "unicode-identifiers", "rule-weight"], extra=bp)
    lowlevel_suite(
        "sk-fan-centroid-501", "models/fan.fll", 501,
        "Fan controller (and/or rules, Centroid from the model) on 501 samples.",
        ["mamdani", "centroid", "no-rule-fires"],
        notes=["Cases where no rule fires: skfuzzy.defuzz raises EmptyMembershipError for centroid/bisector, "
               "reported here as null."])
    terms_suite()

    # (b) skfuzzy.control ----------------------------------------------------------------------------------
    note_exact = ["Compare against Lotfi's exact mode (Integration.Exact / Auto). The tool upsamples the output universe with the "
                  "clip/crossing points of every term but NOT with the intersections between different terms, so the "
                  "result is exact only up to O(dx^2); the tolerance below was set from the measured deviation.",
                  "ControlSystemSimulation clips inputs to the universe (clip_to_bounds=True); the model therefore "
                  "declares lock-range: true."]
    control_suite("skctrl-tipper-centroid", "models/skctrl_tipper.fll", 1001, 2501, "centroid", 1e-5,
                  "skfuzzy.control Mamdani tipper, centroid, piecewise-linear terms on a 0.01 grid.",
                  ["mamdani", "centroid", "skfuzzy-control", "exact"], note_exact)
    control_suite("skctrl-tipper-bisector", "models/generated/skctrl_tipper.bisector.fll", 1001, 2501, "bisector", 2e-5,
                  "Same system with defuzzify_method='bisector'.",
                  ["mamdani", "bisector", "skfuzzy-control", "exact"], note_exact)
    control_suite("skctrl-tipper-gauss-fine", "models/skctrl_tipper_gauss.fll", 1001, 2501, "centroid", 5e-5,
                  "Gaussian food terms are fuzzified by linear interpolation on a 0.01 grid (error ~ 1e-6 per membership).",
                  ["mamdani", "centroid", "skfuzzy-control", "interpolation-error"],
                  note_exact + ["The tolerance is looser than 1e-9 because of the interpolation of Gaussian inputs."])
    control_suite("skctrl-tipper-gauss-coarse", "models/skctrl_tipper_gauss.fll", 21, 51, "centroid", 0.2,
                  "Same Gaussian system on a coarse 0.5 grid (21 input points, 51 output points).",
                  ["mamdani", "centroid", "skfuzzy-control", "interpolation-error"],
                  note_exact + ["Very loose tolerance: Gaussian memberships are linearly interpolated between 0.5-spaced nodes."])


if __name__ == "__main__":
    main()
