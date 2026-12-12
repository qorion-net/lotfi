# /// script
# requires-python = ">=3.10"
# dependencies = []
# ///
"""Golden files from GNU Octave + fuzzy-logic-toolkit (the MATLAB-compatible readfis / evalfis).

Run (from the conformance folder; Docker must be running):   uv run generators/octave_gen.py

The script builds deterministic input sets, starts a throw-away container from a pinned Octave image, installs the
pinned toolkit release inside it, lets generators/octave_eval.m evaluate every case and assembles golden/octave-*.json
from the result. Nothing outside the temporary exchange folder is written except the golden files.
"""
from __future__ import annotations

import re
import subprocess
import sys
import tempfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from common import GOLDEN, ROOT, make_inputs, read_text, write_golden  # noqa: E402
from make_models import FIS_OPS, SMOOTH_OUT  # noqa: E402

IMAGE = "gnuoctave/octave@sha256:b22abbe607c15ed821521ab9cf8a7c466dc47506730a0de9503bd554731b3e32"
TOOLKIT_URL = "https://packages.octave.org/download/fuzzy-logic-toolkit-0.6.2.tar.gz"
EXPECTED_TOOLKIT = "0.6.2"

TOL_SAMPLED = 1e-9
TOL_ARITH = 1e-12


def parse_fis(path: str) -> dict:
    """Names and ranges of the inputs / outputs and the methods of a .fis file."""
    text = read_text(ROOT / path)
    info = {"inputs": [], "outputs": [], "type": re.search(r"Type='(\w+)'", text).group(1)}
    for kind, key in (("Input", "inputs"), ("Output", "outputs")):
        for m in re.finditer(rf"\[{kind}\d+\]\nName='([^']+)'\nRange=\[(\S+) (\S+)\]", text):
            info[key].append((m.group(1), float(m.group(2)), float(m.group(3))))
    info["defuzz"] = re.search(r"DefuzzMethod='(\w+)'", text).group(1)
    return info


class Suite:
    def __init__(self, name, model, num_points, description, features, tolerance, inputs=None, notes=None,
                 quirks=None, derive_bisector=False, **input_kwargs):
        self.name, self.model, self.num_points = name, model, num_points
        self.description, self.features, self.tolerance = description, features, tolerance
        self.notes, self.quirks, self.derive_bisector = notes or [], quirks or [], derive_bisector
        self.info = parse_fis(model)
        if inputs is None:
            ranges = [(lo, hi) for _, lo, hi in self.info["inputs"]]
            inputs = make_inputs(ranges, name, oor=False, **input_kwargs)
        self.inputs = inputs


def fan_extra() -> list[tuple[str, list[float]]]:
    return [("breakpoint", [t, h]) for t in (0, 8, 12, 18, 22, 26, 32, 34, 40) for h in (0, 20, 50, 100)]


def build_suites() -> list[Suite]:
    suites: list[Suite] = []
    bis_quirk = ("evalfis' defuzz() bisector returns the 1-based INDEX of the sample, not its x coordinate; "
                 "outDerivedX = min + (index - 1) * (max - min) / (num_points - 1) is added for convenience "
                 "(derived by the generator, not produced by the tool).")
    for d in ("centroid", "bisector", "mom", "som", "lom"):
        model = "models/fan.fis" if d == "centroid" else f"models/generated/fan.{d}.fis"
        suites.append(Suite(
            f"octave-fan-{d}-101", model, 101,
            f"Mamdani fan controller (min/max/min/max), defuzzMethod '{d}', evalfis num_points = 101.",
            ["mamdani", d, "riemann-sampling", "negation", "dont-care", "rule-weight", "or-connection"],
            TOL_SAMPLED, extra=fan_extra(), grid=9, n_random=40,
            quirks=[bis_quirk] if d == "bisector" else [], derive_bisector=d == "bisector"))
    for d in ("centroid", "bisector", "mom"):
        model = "models/fan.fis" if d == "centroid" else f"models/generated/fan.{d}.fis"
        suites.append(Suite(
            f"octave-fan-{d}-1001", model, 1001,
            f"Same system, evalfis num_points = 1001, defuzzMethod '{d}'.",
            ["mamdani", d, "riemann-sampling"], TOL_SAMPLED, extra=fan_extra(), grid=9, n_random=40,
            quirks=[bis_quirk] if d == "bisector" else [], derive_bisector=d == "bisector"))
    method_names = {"a": "prod / algebraic_sum / prod / max", "b": "bounded_difference / bounded_sum / bounded_difference / sum",
                    "c": "einstein_product / einstein_sum / min / algebraic_sum",
                    "d": "hamacher_product / hamacher_sum / prod / bounded_sum", "e": "drastic_product / drastic_sum / min / max"}
    for key in FIS_OPS:
        suites.append(Suite(
            f"octave-fan-{key}", f"models/generated/fan.{key}.fis", 101,
            f"Mamdani fan controller, And/Or/Imp/Agg = {method_names[key.split('-')[1]]}, centroid, 101 points.",
            ["mamdani", "centroid", "operator-combination"], TOL_SAMPLED, extra=fan_extra(), grid=9, n_random=40))
    smooth_features = [m[1] for m in SMOOTH_OUT]
    suites.append(Suite(
        "octave-smooth-centroid-101", "models/smooth.fis", 101,
        "Mamdani with one output holding every output membership function type the toolkit has "
        "(" + ", ".join(smooth_features) + "); nine rules, one per output term.",
        ["mamdani", "centroid", *smooth_features], TOL_SAMPLED, grid=41, n_random=40, edges=True))
    s_in_extra = [("edge", [e, r]) for e in (-10, 0, 10) for r in (-5, 5)] + [("nofire", [-10, 0]), ("nofire", [-8, 0.25])]
    for kind in ("const", "linear"):
        for dz in ("wtaver", "wtsum"):
            suites.append(Suite(
                f"octave-sugeno-{kind}-{dz}", f"models/generated/sugeno_{kind}.{dz}.fis", 101,
                f"Sugeno with {'constant' if kind == 'const' else 'linear'} consequents, defuzzMethod '{dz}', "
                "AndMethod prod / OrMethod max, NOT and OR-connected rule with weight 0.3.",
                ["sugeno", kind, dz, "negation", "rule-weight", "or-connection"], TOL_ARITH, extra=s_in_extra,
                grid=9, n_random=40))
    for key, desc in (("min", "AndMethod min / OrMethod max"), ("alg", "AndMethod algebraic_product / OrMethod algebraic_sum")):
        suites.append(Suite(
            f"octave-sugeno-const-wtaver-{key}", f"models/generated/sugeno_const.wtaver.{key}.fis", 101,
            f"Sugeno constant wtaver with {desc}.", ["sugeno", "constant", "wtaver", "operator-combination"], TOL_ARITH,
            extra=s_in_extra, grid=9, n_random=40))
    suites.append(Suite(
        "octave-sugeno-const-wtaver-aggmax", "models/generated/sugeno_const.wtaver.aggmax.fis", 101,
        "Sugeno constant wtaver with AggMethod 'max': rules that share a consequent location are merged with max "
        "(the toolkit merges equal singleton locations with AggMethod) instead of being summed.",
        ["sugeno", "constant", "wtaver", "aggregation-of-equal-locations"], TOL_ARITH, extra=s_in_extra, grid=9, n_random=40,
        notes=["Informational for Lotfi: SPEC 2.5 sums over rules (no aggregation for Sugeno)."]))
    from make_models import FIS_PROBE_TERMS
    probe_inputs = [("grid", [10 * i / 80, 5.0]) for i in range(81)]
    probe_inputs += [t for t in make_inputs([(0, 10)], "octave-mf-probe", grid=2, n_random=60, oor=False, edges=False)
                     if t[0] == "random"]
    probe_inputs = [(tag, [vec[0], 5.0]) for tag, vec in probe_inputs]
    suites.append(Suite(
        "octave-mf-probe", "models/generated/probe_mf.fis", 101,
        "Membership probe for every input membership function the toolkit supports: Sugeno wtsum, output m_<mf> equals "
        "the degree of <mf> at x ('bias' is an always-1 helper input kept at 5).",
        ["membership-functions", *sorted({t for _, t, _ in FIS_PROBE_TERMS})], TOL_ARITH, inputs=probe_inputs,
        notes=["dsigmfbig uses a negative second slope: the toolkit clamps the difference to [0, 1] "
               "(FuzzyLite's SigmoidDifference takes |a - b| instead)."]))
    return suites


def run_octave(suites: list[Suite], workdir: Path) -> dict[str, list[list[float | None]]]:
    jobs = []
    for s in suites:
        (workdir / f"{s.name}.in.csv").write_text(
            "".join(",".join(repr(v) for v in vec) + "\n" for _, vec in s.inputs), encoding="utf-8", newline="\n")
        jobs.append(f"{s.name}\t{s.model}\t{s.num_points}")
    (workdir / "jobs.txt").write_text("\n".join(jobs) + "\n", encoding="utf-8", newline="\n")
    script = (f"pkg install '{TOOLKIT_URL}'; run('/work/conformance/generators/octave_eval.m');")
    cmd = ["docker", "run", "--rm", "-v", f"{ROOT}:/work/conformance:ro", "-v", f"{workdir}:/work/io", IMAGE,
           "octave-cli", "--eval", script]
    done = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8")
    if done.returncode != 0:
        sys.exit(f"octave failed:\n{done.stdout}\n{done.stderr}")
    results = {}
    for s in suites:
        rows = []
        for line in (workdir / f"{s.name}.out.csv").read_text(encoding="utf-8").splitlines():
            if line == "ERR":
                rows.append(None)
            else:
                rows.append([None if v in ("NaN", "nan") else float(v) for v in line.split(",")])
        assert len(rows) == len(s.inputs), s.name
        results[s.name] = rows
    return results


def main() -> None:
    GOLDEN.mkdir(exist_ok=True)
    suites = build_suites()
    with tempfile.TemporaryDirectory(prefix="octave-gen-") as tmp:
        workdir = Path(tmp)
        results = run_octave(suites, workdir)
        meta = dict(line.split("=", 1) for line in (workdir / "meta.txt").read_text().split())
    if meta["fuzzy-logic-toolkit"] != EXPECTED_TOOLKIT:
        sys.exit(f"unexpected toolkit version {meta['fuzzy-logic-toolkit']}")
    reference = {
        "tool": "octave-fuzzy-logic-toolkit",
        "version": meta["fuzzy-logic-toolkit"],
        "generator": "generators/octave_gen.py",
        "environment": f"GNU Octave {meta['octave']} ({IMAGE})",
    }
    for s in suites:
        rows = results[s.name]
        n_out = len(s.info["outputs"])
        cases, derived = [], []
        errors = 0
        for (tag, vec), row in zip(s.inputs, rows):
            if row is None:
                errors += 1
                cases.append(("error", vec, [None] * n_out))
                derived.append([None] * n_out)
            else:
                cases.append((tag, vec, row))
                if s.derive_bisector:
                    lo, hi = s.info["outputs"][0][1:]
                    derived.append([lo + (row[0] - 1) * (hi - lo) / (s.num_points - 1)])
        integration = ({"kind": "riemann", "resolution": s.num_points} if s.info["type"] == "mamdani"
                       else {"kind": "none", "resolution": 0})
        notes = list(s.notes) + list(s.quirks)
        if errors:
            notes.append(f"{errors} case(s) tagged 'error': evalfis raised an error (empty aggregated Sugeno set) and "
                         "'out' is null; they are not NaN results.")
        header = {
            "reference": reference,
            "model": {"path": s.model, "format": "fis"},
            "integration": integration,
            "tolerance": s.tolerance,
            "description": s.description,
            "features": s.features,
        }
        if notes:
            header["notes"] = notes
        write_golden(
            s.name, header, [n for n, _, _ in s.info["inputs"]], [n for n, _, _ in s.info["outputs"]], cases,
            extra_case_fields={"outDerivedX": derived} if s.derive_bisector else None)
        print(f"{s.name}: {len(cases)} cases ({errors} errors)")


if __name__ == "__main__":
    main()
