# /// script
# requires-python = ">=3.12,<3.13"
# dependencies = ["pyfuzzylite==8.0.6"]
# ///
"""Golden files from pyfuzzylite (the FuzzyLite author's Python port).

Run (from the conformance folder):   uv run generators/fuzzylite_gen.py
Every model is loaded with fuzzylite.FllImporter and evaluated with Engine.process(); nothing is
re-implemented here. The probe models (models/generated/probe_*.fll) are Takagi-Sugeno systems whose
WeightedSum output equals the activation degree of one rule, so they test single membership
functions / hedges / operators.
"""
from __future__ import annotations

import sys
import warnings
from importlib import metadata
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))

import fuzzylite as fl  # noqa: E402

from common import GOLDEN, MODELS, ROOT, linspace, make_inputs, read_text, write_golden  # noqa: E402
from make_models import DEFUZZ_KINDS, DEFUZZ_RESOLUTIONS, LOGIC_OPS, MAMDANI_OPS  # noqa: E402

TOOL = {
    "tool": "pyfuzzylite",
    "version": metadata.version("pyfuzzylite"),
    "generator": "generators/fuzzylite_gen.py",
    "environment": f"CPython {sys.version_info.major}.{sys.version_info.minor}, numpy {np.__version__}",
}

SAMPLED = 1e-9   # sampled integral defuzzifiers: same sample grid + same summation order
ARITH = 1e-12    # closed-form arithmetic only


def load(path: str) -> fl.Engine:
    return fl.FllImporter().from_string(read_text(ROOT / path))


def evaluate(engine: fl.Engine, vec: list[float]) -> list[float]:
    for variable, value in zip(engine.input_variables, vec):
        variable.value = value
    with warnings.catch_warnings(), np.errstate(all="ignore"):
        warnings.simplefilter("ignore")
        engine.process()
    return [float(np.squeeze(v.value)) for v in engine.output_variables]


def ranges_of(engine: fl.Engine) -> list[tuple[float, float]]:
    return [(v.minimum, v.maximum) for v in engine.input_variables]


def tipper_breakpoints() -> list[tuple[str, list[float]]]:
    return [("breakpoint", [s, f]) for s in (0, 2, 4, 5, 6, 8, 10) for f in (0, 5, 10)]


def run(
    suite: str,
    model: str,
    integration: dict,
    tolerance: float,
    description: str,
    features: list[str],
    inputs: list[tuple[str, list[float]]] | None = None,
    notes: list[str] | None = None,
    **input_kwargs,
) -> None:
    engine = load(model)
    if inputs is None:
        inputs = make_inputs(ranges_of(engine), suite, **input_kwargs)
    cases = [(tag, vec, evaluate(engine, vec)) for tag, vec in inputs]
    header = {
        "reference": TOOL,
        "model": {"path": model, "format": "fll"},
        "integration": integration,
        "tolerance": tolerance,
        "description": description,
        "features": features,
    }
    if notes:
        header["notes"] = notes
    write_golden(
        suite, header, [v.name for v in engine.input_variables], [v.name for v in engine.output_variables], cases,
    )
    print(f"{suite}: {len(cases)} cases")


def midpoint(n: int | None, **extra) -> dict:
    return {"kind": "midpoint", "resolution": n, **extra}


NONE = {"kind": "none", "resolution": 0}


def main() -> None:
    GOLDEN.mkdir(exist_ok=True)

    # ---- Mamdani with each integral defuzzifier at two resolutions (tipper model) -----------------------
    for kind, fll_name in DEFUZZ_KINDS.items():
        for res in DEFUZZ_RESOLUTIONS:
            run(
                f"fl-defuzz-{kind}-{res}", f"models/generated/tipper.{kind}-{res}.fll", midpoint(res), SAMPLED,
                f"Mamdani tipper, {fll_name} defuzzifier on {res} midpoint samples "
                f"({'FuzzyLite default resolution, written without a number in the .fll' if res == 1000 else 'explicit resolution'}).",
                ["mamdani", fll_name.lower(), "midpoint-sampling", "default-operators", "plateau-ties"],
                extra=tipper_breakpoints(),
            )

    # ---- operator combinations --------------------------------------------------------------------------
    run("fl-fan-default", "models/fan.fll", midpoint(500), SAMPLED,
        "Mamdani fan controller with the default operators (Minimum/Maximum/Minimum/Maximum).",
        ["mamdani", "centroid", "and-or-precedence", "default-operators"])
    for key, (conj, disj, imp, agg) in MAMDANI_OPS.items():
        run(f"fl-fan-{key}", f"models/generated/fan.{key}.fll", midpoint(500), SAMPLED,
            f"Mamdani fan controller: conjunction {conj}, disjunction {disj}, implication {imp}, aggregation {agg}.",
            ["mamdani", "centroid", conj, disj, imp, agg])

    # ---- other Mamdani models ---------------------------------------------------------------------------
    run("fl-unicode", "models/restauracja.fll", midpoint(500), SAMPLED,
        "Mamdani with Polish diacritics in variable, term and rule-block names; one weighted rule.",
        ["mamdani", "centroid", "unicode-identifiers", "rule-weight"], extra=tipper_breakpoints())
    run("fl-npc-brain", "models/npc_brain.fll",
        midpoint(None, perOutput={"attack": 400, "flee": 300, "shout": 200}, source="model"), SAMPLED,
        "Three inputs / three outputs; each output has its own aggregation and defuzzifier "
        "(attack: Maximum+Centroid, flee: BoundedSum+Bisector, shout: Maximum+LargestOfMaximum). "
        "Hedges not/very/somewhat, rule weights, parentheses, multiple consequents.",
        ["mamdani", "multiple-outputs", "hedges", "rule-weight", "parentheses", "per-output-defuzzifier",
         "centroid", "bisector", "largest-of-maximum", "bounded-sum-aggregation"],
        grid=5, n_random=60)
    nofire = [("nofire", [5, 5]), ("nofire", [4.5, 5.5]), ("nofire", [3.5, 6.5]), ("nofire", [5, 0]), ("nofire", [0, 5]),
              ("nofire", [5, 10]), ("nofire", [10, 5])]
    run("fl-default-lock", "models/default_lock.fll", midpoint(300), SAMPLED,
        "Coverage gaps with per-output default (42, NaN, 150 clipped by lock-range, -20) and lock-range on input x "
        "(input y is not locked, so out-of-range y is used as is).",
        ["mamdani", "default-value", "lock-range", "out-of-range-input", "no-rule-fires", "nan-output"],
        extra=nofire,
        notes=["null in out means NaN (output with default: nan and no rule fired).",
               "Cases tagged oor feed values outside the declared range; with lock-range: true they are clamped by the "
               "reference tool, with lock-range: false they are used unchanged."])
    run("fl-thermostat", "models/thermostat.fll", midpoint(500), SAMPLED,
        "Mamdani with smooth terms: ZShape, SShape, Gaussian, Sigmoid, Bell inputs; Gaussian, PiShape, Bell, "
        "SigmoidDifference outputs. Not piecewise linear, so exact pipelines must approximate.",
        ["mamdani", "centroid", "smooth-output-terms", "hedge-not", "nonlinear"], grid=11)

    # ---- Takagi-Sugeno and Tsukamoto --------------------------------------------------------------------
    sugeno_extra = [("nofire", [e, 0.0]) for e in (-10, -3, 0, 3, 10)] + [("nofire", [0.0, r]) for r in (-0.5, 0.0, 0.5)]
    run("fl-sugeno-const", "models/sugeno_const.fll", NONE, ARITH,
        "Constant consequents; power_avg=WeightedAverage (NaN when nothing fires), power_sum=WeightedSum "
        "(lock-range clips), power_def=WeightedAverage with default 25; AlgebraicProduct/AlgebraicSum; weighted rule.",
        ["sugeno", "constant", "weighted-average", "weighted-sum", "default-value", "lock-range", "rule-weight",
         "no-rule-fires"], extra=sugeno_extra, grid=9,
        notes=["power_sum: with nothing firing, pyfuzzylite 8 yields NaN (0/0 inside WeightedSum) so the output is "
               "null; see NOTES.md."])
    run("fl-sugeno-const-aggmax", "models/generated/sugeno_const.aggmax.fll", NONE, ARITH,
        "Same as fl-sugeno-const but with 'aggregation: Maximum' on the outputs. INFORMATIONAL: pyfuzzylite 8 "
        "aggregates the activation degrees of rules that share a consequent term with the output aggregation "
        "operator before the weighted defuzzifier runs; SPEC section 2.5 (sum over rules) does not.",
        ["sugeno", "constant", "aggregation-of-same-term", "informational"], extra=sugeno_extra, grid=9,
        notes=["Do not treat a mismatch here as a Lotfi bug; it documents a pyfuzzylite 8 behaviour."])
    run("fl-sugeno-linear", "models/sugeno_linear.fll", NONE, ARITH,
        "Linear consequents (with and without the constant term); y_avg=WeightedAverage, y_sum=WeightedSum "
        "clipped by lock-range to [-20, 20]; coverage gap for x1 in (4, 6).",
        ["sugeno", "linear", "weighted-average", "weighted-sum", "lock-range", "default-value", "rule-weight",
         "no-rule-fires"], extra=[("nofire", [5, -3]), ("nofire", [5, -5]), ("nofire", [4.5, -2])], grid=9)
    run("fl-tsukamoto-valve", "models/tsukamoto_valve.fll", NONE, ARITH,
        "Tsukamoto with ZShape, SShape and increasing/decreasing Ramp consequents, WeightedAverage; "
        "gaps in the inputs leave some points without any firing rule (NaN, reported as null).",
        ["tsukamoto", "zshape", "sshape", "ramp", "weighted-average", "rule-weight", "no-rule-fires"], grid=11,
        extra=[("nofire", [7, 50]), ("nofire", [10, 50]), ("nofire", [9, 45])])
    run("fl-tsukamoto-smooth", "models/tsukamoto_smooth.fll", NONE, ARITH,
        "Tsukamoto with Sigmoid (increasing and decreasing), Concave and Ramp consequents; every rule fires "
        "everywhere because the inputs are Gaussian; Sigmoid rules are weighted 0.9 so their inverse stays finite.",
        ["tsukamoto", "sigmoid", "concave", "ramp", "weighted-average", "rule-weight"], grid=21, n_random=60,
        oor=False)

    # ---- membership functions (probe) --------------------------------------------------------------------
    probe_inputs = [("grid", [v]) for v in linspace(0, 10, 81)]
    rng_inputs = make_inputs([(0, 10)], "fl-terms", grid=2, n_random=60, oor=False, edges=False)
    probe_inputs += [t for t in rng_inputs if t[0] == "random"]
    probe_inputs += [("edge", [v]) for v in (1e-9, 10 - 1e-9, 2.0000000001, 4.9999999999, 5.0000000001)]
    run("fl-terms", "models/generated/probe_terms.fll", NONE, ARITH,
        "Membership probe (m_<term> = degree of <term> at x) for every FuzzyLite term type SPEC 2.2 lists - Triangle, "
        "Trapezoid, Gaussian, GaussianProduct, Bell, Sigmoid, SigmoidDifference, SigmoidProduct, ZShape, SShape, "
        "PiShape, Ramp, Rectangle, Cosine, Concave, Spike, Binary, Discrete - several with a non-default height "
        "(suffix _h), plus negative sigmoid slope, SigmoidDifference with a negative falling slope (|a-b|) and "
        "decreasing Ramp.",
        ["membership-functions", "term-heights", "all-term-types"], inputs=probe_inputs)
    oor_inputs = [("oor", [v]) for v in (-50, -5, -1, -0.001, 10.001, 12, 15, 100)]
    run("fl-terms-oor", "models/generated/probe_terms.fll", NONE, ARITH,
        "Same probe model, inputs outside [0, 10] (input lock-range is false, so the value is used as is). "
        "Discrete is the interesting one: pyfuzzylite interpolates with numpy.interp which clamps to the end "
        "values instead of returning 0.",
        ["membership-functions", "out-of-range-input", "extrapolation"], inputs=oor_inputs,
        notes=["Tool-specific extrapolation (see NOTES.md); a consumer may skip this suite if it chooses different "
               "semantics for Discrete outside its x-range."])
    run("fl-hedges", "models/generated/probe_hedges.fll", NONE, ARITH,
        "Hedge probe: not, very, somewhat, extremely, seldom and chains (applied right to left) on a Triangle and an SShape.",
        ["hedges", "hedge-chains"], inputs=[("grid", [v]) for v in linspace(0, 10, 81)] +
        [t for t in make_inputs([(0, 10)], "fl-hedges", grid=2, n_random=60, oor=False, edges=False) if t[0] == "random"])
    for key, (conj, disj) in LOGIC_OPS.items():
        run(f"fl-logic-{key}", f"models/generated/probe_logic.{key}.fll", NONE, ARITH,
            f"Antecedent probe: conjunction {conj}, disjunction {disj}; and/or precedence, parentheses, chains, "
            "hedged propositions and rule weights (outputs are rule activation degrees).",
            ["conjunction", "disjunction", "precedence", "parentheses", "rule-weight", conj, disj],
            grid=5, n_random=60, oor=False)


if __name__ == "__main__":
    main()
