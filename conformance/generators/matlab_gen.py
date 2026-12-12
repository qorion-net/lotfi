# /// script
# requires-python = ">=3.10"
# dependencies = []
# ///
"""Golden files from MATLAB and the Fuzzy Logic Toolbox (readfis / evalfis / writeFIS).

Run from the conformance folder (needs a licensed MATLAB with the Fuzzy Logic Toolbox, and the .NET SDK):

    uv run generators/make_models.py
    uv run generators/matlab_gen.py --matlab "C:/Program Files/MATLAB/R2026b/bin/matlab.exe"

`--matlab` may be replaced by the LOTFI_MATLAB environment variable or by `matlab` on PATH. MATLAB only runs with
`-batch` (no window). The script

1. runs `dotnet run --project generators/Lotfi.GoldenGen -c Release -- fis-export`, which writes
   models/written-by-lotfi/*.fis with Lotfi's .fis writer (definitions in
   tests/Lotfi.Conformance.Tests/Harness/FisExports.cs);
2. has MATLAB run generators/matlab_build.m, which builds systems in MATLAB code and writes them with writeFIS into
   models/written-by-matlab/*.fis;
3. builds deterministic input sets (the matlab-* suites that mirror an octave-* suite use the Octave suite's inputs,
   plus inputs outside the ranges, which Octave refuses) and has MATLAB run generators/matlab_eval.m: readfis, then
   evalfis on every case. generators/matlab/ holds operator functions for the Octave toolkit's operator names, which
   MATLAB does not have;
4. writes golden/matlab-*.json. It stops when the MATLAB release or toolbox version is not the expected one, or when
   readfis raises a warning for a file Lotfi wrote.

Nothing outside models/written-by-*/, golden/matlab-*.json and a temporary folder is written.
"""
from __future__ import annotations

import argparse
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from common import ROOT, make_inputs, read_text, write_golden  # noqa: E402
from make_models import FIS_MATLAB_OPS, FIS_MATLAB_PROBE_TERMS, FIS_OPS, SMOOTH_OUT  # noqa: E402

GENERATORS = Path(__file__).resolve().parent
EXPECTED_RELEASE = "2026b"
EXPECTED_TOOLBOX = "26.2"
TOOL = "matlab-fuzzy-logic-toolbox"

TOL_SAMPLED = 1e-9
TOL_ARITH = 1e-12

FIS_DEFUZZ = ("centroid", "bisector", "mom", "som", "lom")


def identifier(name: str) -> str:
    """The variable name Lotfi's .fis reader gives a MATLAB name (FisNames.Sanitize for the names used here)."""
    text = re.sub(r"\W", "_", name)
    return text if re.match(r"[^\W\d]", text) else "_" + text


def parse_fis(path: str) -> dict:
    """Type, defuzzification method, and the names and ranges of the inputs and outputs of a .fis file."""
    text = read_text(ROOT / path).replace("\r\n", "\n")
    info = {"inputs": [], "outputs": [], "type": re.search(r"Type='(\w+)'", text).group(1)}
    for kind, key in (("Input", "inputs"), ("Output", "outputs")):
        for m in re.finditer(rf"\[{kind}\d+\]\nName='([^']+)'\nRange=\[(\S+) (\S+)\]", text):
            info[key].append((identifier(m.group(1)), float(m.group(2)), float(m.group(3))))
    info["defuzz"] = re.search(r"DefuzzMethod='(\w+)'", text).group(1)
    return info


class Suite:
    """One golden file: a model, the number of sample points passed to evalfisOptions, and the cases."""

    def __init__(self, name: str, model: str, num_points: int, description: str, features: list[str],
                 tolerance: float, inputs=None, notes=None, mirror: str | None = None, lotfi_written: bool = False,
                 seed: str | None = None, oor: bool = True, **input_kwargs):
        self.name, self.model, self.num_points = name, model, num_points
        self.description, self.features, self.tolerance = description, features, tolerance
        self.notes, self.mirror, self.lotfi_written = list(notes or []), mirror, lotfi_written
        self.info = parse_fis(model)
        if inputs is None:
            ranges = [(lo, hi) for _, lo, hi in self.info["inputs"]]
            inputs = make_inputs(ranges, seed or mirror or name, oor=oor, **input_kwargs)
        self.inputs = inputs
        if mirror:
            self.notes.insert(0, f"Same model and inputs as {mirror} (generators/octave_gen.py), plus the inputs outside "
                                 "the ranges (tag 'oor') that Octave's evalfis refuses.")
        self.mamdani = self.info["type"] == "mamdani"


def fan_extra() -> list[tuple[str, list[float]]]:
    return [("breakpoint", [t, h]) for t in (0, 8, 12, 18, 22, 26, 32, 34, 40) for h in (0, 20, 50, 100)]


OPS_NOTE = ("MATLAB has no built-in operator of these names (the Octave fuzzy-logic-toolkit's); readfis requires a "
            "function of that name on the path. The generator adds generators/matlab/*.m: the FuzzyLite formula for "
            "two arguments, and for one argument a fold over the rows from first to last. So this suite checks how "
            "MATLAB applies custom operators (a rule's AND/OR method receives one degree per input, 1 for an unused "
            "input of an AND rule; the aggregation method receives the rule-by-sample matrix), not formulas defined "
            "by MathWorks.")


def build_suites(models_written: bool = True) -> list[Suite]:
    suites: list[Suite] = []
    fan_kwargs = dict(extra=fan_extra(), grid=9, n_random=40)
    fan_features = ["mamdani", "riemann-sampling", "negation", "dont-care", "rule-weight", "or-connection"]

    def fan_model(d: str) -> str:
        return "models/fan.fis" if d == "centroid" else f"models/generated/fan.{d}.fis"

    for d in FIS_DEFUZZ:
        suites.append(Suite(
            f"matlab-fan-{d}-101", fan_model(d), 101,
            f"Mamdani fan controller (min/max/min/max), DefuzzMethod '{d}', evalfis NumSamplePoints 101 (the default).",
            [*fan_features, d], TOL_SAMPLED, mirror=f"octave-fan-{d}-101", **fan_kwargs))
    for d in ("centroid", "bisector", "mom"):
        suites.append(Suite(
            f"matlab-fan-{d}-1001", fan_model(d), 1001, f"Same system, NumSamplePoints 1001, DefuzzMethod '{d}'.",
            [*fan_features, d], TOL_SAMPLED, mirror=f"octave-fan-{d}-1001", **fan_kwargs))
    for d in ("som", "lom"):
        suites.append(Suite(
            f"matlab-fan-{d}-1001", fan_model(d), 1001, f"Same system, NumSamplePoints 1001, DefuzzMethod '{d}'.",
            [*fan_features, d], TOL_SAMPLED, **fan_kwargs))
    for d in FIS_DEFUZZ:
        suites.append(Suite(
            f"matlab-fan-{d}-11", fan_model(d), 11,
            f"Same system, NumSamplePoints 11 (a coarse grid: ties and gaps between samples), DefuzzMethod '{d}'.",
            [*fan_features, d], TOL_SAMPLED, **fan_kwargs))
    suites.append(Suite(
        "matlab-fan-centroid-5001", "models/fan.fis", 5001, "Same system, NumSamplePoints 5001, centroid.",
        [*fan_features, "centroid"], TOL_SAMPLED, **fan_kwargs))

    method_names = {"a": "prod / algebraic_sum / prod / max", "b": "bounded_difference / bounded_sum / bounded_difference / sum",
                    "c": "einstein_product / einstein_sum / min / algebraic_sum",
                    "d": "hamacher_product / hamacher_sum / prod / bounded_sum", "e": "drastic_product / drastic_sum / min / max"}
    for key in FIS_OPS:
        suites.append(Suite(
            f"matlab-fan-{key}", f"models/generated/fan.{key}.fis", 101,
            f"Mamdani fan controller, And/Or/Imp/Agg = {method_names[key.split('-')[1]]} (the Octave toolkit's names), "
            "centroid, 101 points.",
            ["mamdani", "centroid", "operator-combination", "custom-operator-functions"], TOL_SAMPLED,
            mirror=f"octave-fan-{key}", notes=[OPS_NOTE], **fan_kwargs))
    for key, (a, o, i, g) in FIS_MATLAB_OPS.items():
        suites.append(Suite(
            f"matlab-fan-{key}", f"models/generated/fan.{key}.fis", 101,
            f"Mamdani fan controller with MATLAB's built-in methods, And/Or/Imp/Agg = {a} / {o} / {i} / {g}, centroid, "
            "101 points.",
            ["mamdani", "centroid", "operator-combination", f"and-{a}", f"or-{o}", f"imp-{i}", f"agg-{g}"], TOL_SAMPLED,
            seed=f"matlab-fan-{key}", **fan_kwargs))

    smooth_features = [m[1] for m in SMOOTH_OUT]
    suites.append(Suite(
        "matlab-smooth-centroid-101", "models/smooth.fis", 101,
        "Mamdani with one output holding gaussmf, gbellmf, sigmf, dsigmf, psigmf, gauss2mf, zmf, smf and pimf terms; "
        "nine rules, one per output term.",
        ["mamdani", "centroid", *smooth_features], TOL_SAMPLED, mirror="octave-smooth-centroid-101", grid=41, n_random=40,
        edges=True))

    s_in_extra = [("edge", [e, r]) for e in (-10, 0, 10) for r in (-5, 5)] + [("nofire", [-10, 0]), ("nofire", [-8, 0.25])]
    sugeno_note = ("With no rule firing, MATLAB's evalfis returns the middle of the output range (with a warning, "
                   "switched off here); the Octave toolkit raises an error.")
    for kind in ("const", "linear"):
        for dz in ("wtaver", "wtsum"):
            suites.append(Suite(
                f"matlab-sugeno-{kind}-{dz}", f"models/generated/sugeno_{kind}.{dz}.fis", 101,
                f"Sugeno with {'constant' if kind == 'const' else 'linear'} consequents, DefuzzMethod '{dz}', "
                "AndMethod prod / OrMethod max, NOT and OR-connected rule with weight 0.3.",
                ["sugeno", kind, dz, "negation", "rule-weight", "or-connection", "no-rule-fires"], TOL_ARITH,
                mirror=f"octave-sugeno-{kind}-{dz}", notes=[sugeno_note], extra=s_in_extra, grid=9, n_random=40))
    for key, desc in (("min", "AndMethod min / OrMethod max"),
                      ("alg", "AndMethod algebraic_product / OrMethod algebraic_sum (the Octave toolkit's names)")):
        suites.append(Suite(
            f"matlab-sugeno-const-wtaver-{key}", f"models/generated/sugeno_const.wtaver.{key}.fis", 101,
            f"Sugeno constant wtaver with {desc}.", ["sugeno", "constant", "wtaver", "operator-combination"], TOL_ARITH,
            mirror=f"octave-sugeno-const-wtaver-{key}", notes=[sugeno_note] + ([OPS_NOTE] if key == "alg" else []),
            extra=s_in_extra, grid=9, n_random=40))
    suites.append(Suite(
        "matlab-sugeno-const-wtaver-aggmax", "models/generated/sugeno_const.wtaver.aggmax.fis", 101,
        "Sugeno constant wtaver with AggMethod 'max' in the file. MATLAB's readfis warns that a Sugeno system needs "
        "ImpMethod 'prod' and AggMethod 'sum' and uses those, so every fired rule is summed (the Octave toolkit merges "
        "rules with equal output locations with max).",
        ["sugeno", "constant", "wtaver", "aggregation-ignored"], TOL_ARITH, mirror="octave-sugeno-const-wtaver-aggmax",
        notes=[sugeno_note], extra=s_in_extra, grid=9, n_random=40))
    suites.append(Suite(
        "matlab-sugeno-const-wtaver-probor", "models/generated/sugeno_const.wtaver.probor.fis", 101,
        "Sugeno constant wtaver with AndMethod min / OrMethod probor (MATLAB built-in names).",
        ["sugeno", "constant", "wtaver", "and-min", "or-probor"], TOL_ARITH, notes=[sugeno_note], extra=s_in_extra,
        grid=9, n_random=40))

    probe_inputs = [("grid", [10 * i / 80, 5.0]) for i in range(81)]
    probe_inputs += [t for t in make_inputs([(0, 10)], "octave-mf-probe", grid=2, n_random=60, oor=False, edges=False)
                     if t[0] == "random"]
    probe_inputs = [(tag, [vec[0], 5.0]) for tag, vec in probe_inputs]
    probe_inputs += [("oor", [-1.0, 5.0]), ("oor", [11.0, 5.0])]
    suites.append(Suite(
        "matlab-mf-probe", "models/generated/probe_mf.fis", 101,
        "Membership probe: Sugeno wtsum, output m_<mf> equals the degree of <mf> at x ('bias' is an always-1 helper "
        "input kept at 5).",
        ["membership-functions", "trimf", "trapmf", "gaussmf", "gauss2mf", "gbellmf", "sigmf", "dsigmf", "psigmf", "zmf",
         "smf", "pimf"], TOL_ARITH, inputs=probe_inputs, mirror="octave-mf-probe",
        notes=["MATLAB's dsigmf is |f1 - f2| (dsigmfbig [3 2 -3 8] differs from Octave's clamped difference for x < 5)."]))

    full_inputs = [("grid", [-2 + 14 * i / 112, 5.0]) for i in range(113)]
    full_inputs = [("oor" if not 0 <= v[0] <= 10 else tag, v) for tag, v in full_inputs]
    full_inputs += [("breakpoint", [float(b), 5.0]) for b in (0.5, 1.5, 2.5, 4.5, 5.5, 7.5, 8.5, 9.5)]
    full_inputs += [(t, [vec[0], 5.0]) for t, vec in make_inputs([(0, 10)], "matlab-mf-probe-full", grid=2, n_random=40,
                                                                  oor=False, edges=False) if t == "random"]
    suites.append(Suite(
        "matlab-mf-probe-full", "models/generated/probe_mf_matlab.fis", 101,
        "Membership probe for every MATLAB input membership function, including shoulders (trimf/trapmf with equal "
        "parameters), a zmf step, gauss2mf with c1 > c2, dsigmf with a negative second slope, pimf with b = c, linsmf "
        "and linzmf; x from -2 to 12 on the range [0, 10] (MATLAB evaluates the functions outside the range).",
        ["membership-functions", *sorted({t for _, t, _ in FIS_MATLAB_PROBE_TERMS}), "out-of-range"], TOL_ARITH,
        inputs=full_inputs))

    shoulder_extra = [("nofire", [4.25, 0.1]), ("nofire", [7.25, 0.3]), ("nofire", [4.5, 0.4]), ("breakpoint", [4, 0.4]),
                      ("breakpoint", [7.5, 0.6])]
    for d in FIS_DEFUZZ:
        model = "models/shoulders.fis" if d == "centroid" else f"models/generated/shoulders.{d}.fis"
        for n in (101, 1001) if d == "centroid" else (101, 11) if d == "bisector" else (101,):
            suites.append(Suite(
                f"matlab-shoulders-{d}-{n}", model, n,
                f"Mamdani whose output terms reach the range ends (trapmf [0 0 10 30], trimf [80 100 100]) or are linsmf / "
                f"linzmf, with zmf/smf/linsmf/linzmf inputs that leave gaps where no rule fires; DefuzzMethod '{d}', "
                f"NumSamplePoints {n}.",
                ["mamdani", d, "shoulders", "linsmf", "linzmf", "no-rule-fires", "negation", "rule-weight"], TOL_SAMPLED,
                seed=f"matlab-shoulders-{n}", extra=shoulder_extra, grid=9, n_random=40))
    for d in FIS_DEFUZZ:
        model = "models/hvac.fis" if d == "centroid" else f"models/generated/hvac.{d}.fis"
        for n in (101, 1001) if d == "bisector" else (101,):
            suites.append(Suite(
                f"matlab-hvac-{d}-{n}", model, n,
                f"Mamdani with three inputs and three outputs (ranges 0..5, 200..1800, -20..20); rules that leave outputs "
                f"out, a rule with weight 0, an OR rule, negation; DefuzzMethod '{d}', NumSamplePoints {n}.",
                ["mamdani", d, "multiple-outputs", "dont-care-output", "rule-weight", "or-connection", "negation"],
                TOL_SAMPLED, seed="matlab-hvac", grid=5, n_random=40))
    dispatch_extra = [("nofire", [50, p]) for p in (-20, 0, 20, 40)]
    for dz in ("wtaver", "wtsum"):
        model = "models/dispatch.fis" if dz == "wtaver" else "models/generated/dispatch.wtsum.fis"
        suites.append(Suite(
            f"matlab-dispatch-{dz}", model, 101,
            f"Sugeno with two outputs (constant and linear terms, ranges 0..400 and -50..150), prod / probor, rules that "
            f"leave an output out, an OR rule with one proposition; DefuzzMethod '{dz}'. The 'nofire' cases fire no rule "
            "for 'battery' (MATLAB returns the middle of its range, 50).",
            ["sugeno", dz, "multiple-outputs", "linear", "constant", "no-rule-fires", "negation", "rule-weight"], TOL_ARITH,
            notes=[sugeno_note], seed="matlab-dispatch", extra=dispatch_extra, grid=9, n_random=40))

    if models_written:
        suites += written_suites()
    return suites


def written_suites() -> list[Suite]:
    """Suites on models/written-by-matlab (writeFIS) and models/written-by-lotfi (Lotfi's FisFormat.Write)."""
    suites: list[Suite] = []
    mw = "models/written-by-matlab"
    mw_note = "Model written by MATLAB's writeFIS from generators/matlab_build.m; the values are evalfis on readfis(file)."
    for name, n, desc in (("mamdani", 101, "prod / probor / prod / sum, centroid"),
                          ("mamdani", 1001, "prod / probor / prod / sum, centroid"),
                          ("bisector", 101, "min / max / min / max, bisector"),
                          ("lom", 101, "min / max / min / probor, lom")):
        suites.append(Suite(
            f"matlab-written-{name}-{n}", f"{mw}/mw_{name}.fis", n,
            f"Mamdani built with mamfis/addMF/addRule and written with writeFIS ({desc}), NumSamplePoints {n}: every "
            "smooth and linear membership function type, parameters without a short decimal form, two outputs.",
            ["mamdani", "writefis", "multiple-outputs", "negation", "dont-care", "rule-weight", "or-connection"],
            TOL_SAMPLED, notes=[mw_note], seed=f"matlab-written-{name}", grid=9, n_random=40))
    for name, dz in (("sugeno", "wtaver"), ("sugeno_wtsum", "wtsum")):
        suites.append(Suite(
            f"matlab-written-sugeno-{dz}", f"{mw}/mw_{name}.fis", 101,
            f"Sugeno built with sugfis/addMF/addRule and written with writeFIS, DefuzzMethod '{dz}': constant and linear "
            "terms, two outputs.",
            ["sugeno", dz, "writefis", "multiple-outputs", "negation", "dont-care", "rule-weight", "or-connection"],
            TOL_ARITH, notes=[mw_note], seed="matlab-written-sugeno", grid=9, n_random=40))

    lw = "models/written-by-lotfi"
    lw_note = ("Model written by Lotfi's FisFormat.Write (tests/Lotfi.Conformance.Tests/Harness/FisExports.cs); "
               "MATLAB's readfis read it without a warning.")
    for name, n, file, desc in (("mamdani", 101, "export_mamdani", "min / max / min / max, centroid"),
                                ("mamdani", 1001, "export_mamdani", "min / max / min / max, centroid"),
                                ("ops-bisector", 101, "export_ops", "prod / probor / prod / sum, bisector"),
                                ("mom", 101, "export_mom", "min / max / min / probor, mom"),
                                ("som", 101, "export_som", "min / max / min / max, som"),
                                ("lom", 101, "export_lom", "prod / max / min / max, lom")):
        suites.append(Suite(
            f"matlab-reads-lotfi-{name}-{n}", f"{lw}/{file}.fis", n,
            f"Mamdani climate controller built with Lotfi's C# API and written to .fis ({desc}), NumSamplePoints {n}: "
            "Ramp as linsmf/linzmf, Trapezoid shoulder, Gaussian, Bell, Sigmoid, ZShape, SShape, GaussianProduct, "
            "PiShape, SigmoidProduct, SigmoidDifference; names with spaces; two outputs.",
            ["mamdani", "lotfi-writer", "multiple-outputs", "negation", "dont-care", "rule-weight", "or-connection"],
            TOL_SAMPLED, notes=[lw_note], lotfi_written=True, seed="matlab-reads-lotfi-climate", grid=5, n_random=40))
    for file, dz, rules in (("export_sugeno", "wtaver", "every rule concludes both outputs"),
                            ("export_sugeno_wtsum", "wtsum", "some rules leave an output out")):
        suites.append(Suite(
            f"matlab-reads-lotfi-sugeno-{dz}", f"{lw}/{file}.fis", 101,
            f"Sugeno dispatcher built with Lotfi's C# API and written to .fis, DefuzzMethod '{dz}': Constant and Linear "
            f"terms, two outputs, {rules}.",
            ["sugeno", dz, "lotfi-writer", "multiple-outputs", "negation", "rule-weight", "or-connection"], TOL_ARITH,
            notes=[lw_note], lotfi_written=True, seed="matlab-reads-lotfi-dispatch", grid=5, n_random=40))
    suites.append(Suite(
        "matlab-reads-lotfi-directives-1001", f"{lw}/export_directives.fis", 1001,
        "A system whose .fis carries every Lotfi directive as a '% lotfi:' comment (out-of-range Clamp and Throw, "
        "integration Riemann 1001, default 7, clamp-to-range true). MATLAB reads the comments without a warning and "
        "ignores them; the cases stay inside the ranges and always fire a rule, where the directives do not change "
        "the result.",
        ["mamdani", "centroid", "lotfi-writer", "lotfi-directives"], TOL_SAMPLED, notes=[lw_note], lotfi_written=True,
        oor=False, grid=9, n_random=40))
    return suites


def find_matlab(argument: str | None) -> str:
    candidate = argument or os.environ.get("LOTFI_MATLAB") or shutil.which("matlab")
    if not candidate or not Path(candidate).exists():
        sys.exit("MATLAB not found: pass --matlab <path to matlab(.exe)> or set LOTFI_MATLAB.")
    return candidate


def matlab_string(path: Path) -> str:
    return "'" + str(path).replace("'", "''") + "'"


def run_matlab(matlab: str, statement: str, workdir: Path) -> None:
    command = f"addpath({matlab_string(GENERATORS)}); addpath({matlab_string(GENERATORS / 'matlab')}); {statement}"
    done = subprocess.run([matlab, "-batch", command], cwd=workdir, capture_output=True, text=True, encoding="utf-8",
                          errors="replace")
    if done.returncode != 0:
        sys.exit(f"MATLAB failed ({command}):\n{done.stdout}\n{done.stderr}")


def export_lotfi_models(workdir: Path) -> None:
    project = GENERATORS / "Lotfi.GoldenGen" / "Lotfi.GoldenGen.csproj"
    done = subprocess.run(["dotnet", "run", "--project", str(project), "-c", "Release", "--artifacts-path",
                           str(workdir / "artifacts"), "--", "fis-export"], capture_output=True, text=True,
                          encoding="utf-8", errors="replace")
    if done.returncode != 0:
        sys.exit(f"fis-export failed:\n{done.stdout}\n{done.stderr}")


def run_eval(matlab: str, suites: list[Suite], workdir: Path) -> dict[str, list[list[float | None] | None]]:
    jobs = []
    for s in suites:
        (workdir / f"{s.name}.in.csv").write_text(
            "".join(",".join(repr(float(v)) for v in vec) + "\n" for _, vec in s.inputs), encoding="utf-8", newline="\n")
        jobs.append(f"{s.name}\t{s.model}\t{s.num_points}")
    (workdir / "jobs.txt").write_text("\n".join(jobs) + "\n", encoding="utf-8", newline="\n")
    run_matlab(matlab, f"matlab_eval({matlab_string(workdir)}, {matlab_string(ROOT)})", workdir)
    results = {}
    for s in suites:
        rows: list[list[float | None] | None] = []
        for line in (workdir / f"{s.name}.out.csv").read_text(encoding="utf-8").splitlines():
            rows.append(None if line == "ERR" else [None if v in ("NaN", "nan") else float(v) for v in line.split(",")])
        assert len(rows) == len(s.inputs), s.name
        results[s.name] = rows
    return results


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.split("\n", 1)[0])
    parser.add_argument("--matlab", help="path to the MATLAB executable (default: LOTFI_MATLAB, then PATH)")
    parser.add_argument("--skip-export", action="store_true",
                        help="use the committed models/written-by-lotfi/*.fis instead of running fis-export")
    args = parser.parse_args()
    matlab = find_matlab(args.matlab)

    with tempfile.TemporaryDirectory(prefix="matlab-gen-") as tmp:
        workdir = Path(tmp)
        if not args.skip_export:
            export_lotfi_models(workdir)
        run_matlab(matlab, f"matlab_build({matlab_string(ROOT)}, {matlab_string(workdir)})", workdir)
        built = {line.split("\t")[0]: line.split("\t")[1:] for line in
                 (workdir / "build.txt").read_text(encoding="utf-8").splitlines() if line}
        suites = build_suites()
        results = run_eval(matlab, suites, workdir)
        meta = dict(line.split("=", 1) for line in (workdir / "meta.txt").read_text(encoding="utf-8").splitlines() if line)
        warnings = {}
        for line in (workdir / "warnings.txt").read_text(encoding="utf-8").splitlines():
            suite, wid, message = (line.split("\t") + ["", ""])[:3]
            if wid or message:
                warnings[suite] = (wid, message)

    if meta["release"] != EXPECTED_RELEASE or meta["toolbox"] != EXPECTED_TOOLBOX:
        sys.exit(f"unexpected MATLAB {meta['release']} / Fuzzy Logic Toolbox {meta['toolbox']} "
                 f"(expected {EXPECTED_RELEASE} / {EXPECTED_TOOLBOX}); review the differences, then update the constants")
    for s in suites:
        if s.lotfi_written and s.name in warnings:
            sys.exit(f"readfis warned about {s.model}, which Lotfi wrote: {warnings[s.name]}")

    reference = {"tool": TOOL, "version": meta["toolbox"], "generator": "generators/matlab_gen.py",
                 "environment": f"MATLAB {meta['matlab']}"}
    for s in suites:
        rows = results[s.name]
        n_out = len(s.info["outputs"])
        cases, errors = [], 0
        for (tag, vec), row in zip(s.inputs, rows):
            if row is None:
                errors += 1
                cases.append(("error", vec, [None] * n_out))
            else:
                cases.append((tag, vec, row))
        notes = list(s.notes)
        if s.name in warnings:
            wid, message = warnings[s.name]
            notes.append(f"readfis warned ({wid}): {message}")
        stem = Path(s.model).stem
        if stem in built:
            worst, count = built[stem]
            notes.append(f"writeFIS stores 15 significant digits: over {count} grid inputs, evalfis on the system in "
                         f"memory and on the file differ by at most {float(worst):.3g}.")
        if errors:
            notes.append(f"{errors} case(s) tagged 'error': evalfis raised an error and 'out' is null.")
        header = {
            "reference": reference,
            "model": {"path": s.model, "format": "fis"},
            "integration": {"kind": "riemann", "resolution": s.num_points} if s.mamdani else {"kind": "none", "resolution": 0},
            "tolerance": s.tolerance,
            "description": s.description,
            "features": s.features,
        }
        if notes:
            header["notes"] = notes
        write_golden(s.name, header, [n for n, _, _ in s.info["inputs"]], [n for n, _, _ in s.info["outputs"]], cases)
        print(f"{s.name}: {len(cases)} cases ({errors} errors){' [readfis warning]' if s.name in warnings else ''}")


if __name__ == "__main__":
    main()
