"""Shared helpers for the conformance generators: deterministic input sets and golden-file writing.

Only the Python standard library is used here so that every generator can import it regardless of
which third-party reference tool it runs.
"""
from __future__ import annotations

import itertools
import json
import math
import random
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MODELS = ROOT / "models"
GOLDEN = ROOT / "golden"


def num(x: float | None) -> str:
    """Format a number with 17 significant digits; NaN / None become JSON null."""
    if x is None:
        return "null"
    x = float(x)
    if math.isnan(x):
        return "null"
    if math.isinf(x):
        raise ValueError("infinite values cannot be stored in a golden file")
    text = format(x, ".17g")
    if text == "-0":
        text = "0"
    return text


def read_text(path: Path) -> str:
    """Read a UTF-8 file, refusing a BOM (models must be BOM-free)."""
    data = path.read_bytes()
    if data.startswith(b"\xef\xbb\xbf"):
        raise ValueError(f"{path} starts with a UTF-8 BOM")
    return data.decode("utf-8")


def write_text(path: Path, text: str) -> None:
    """Write UTF-8 without BOM and with LF line endings."""
    path.parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(text)


def linspace(lo: float, hi: float, n: int) -> list[float]:
    if n == 1:
        return [lo]
    return [lo + (hi - lo) * i / (n - 1) for i in range(n)]


def make_inputs(
    ranges: list[tuple[float, float]],
    seed_name: str,
    grid: int = 9,
    n_random: int = 40,
    oor: bool = True,
    edges: bool = True,
    extra: list[tuple[str, list[float]]] | None = None,
) -> list[tuple[str, list[float]]]:
    """Deterministic list of (tag, input vector).

    * grid   - full cartesian product of `grid` equally spaced values per input, both ends included
    * random - uniform points rounded to 6 decimals, seeded from the suite name (CRC-32)
    * edge   - every combination of {min, middle, max}
    * oor    - one input at a time 10 % outside the range (the others in the middle)
    * extra  - suite specific deliberate cases
    """
    rng = random.Random(zlib.crc32(seed_name.encode("utf-8")))
    cases: list[tuple[str, list[float]]] = []
    seen: set[tuple[float, ...]] = set()

    def add(tag: str, vec: list[float]) -> None:
        key = tuple(vec)
        if key not in seen:
            seen.add(key)
            cases.append((tag, list(vec)))

    axes = [linspace(lo, hi, grid) for lo, hi in ranges]
    for vec in itertools.product(*axes):
        add("grid", list(vec))
    for _ in range(n_random):
        add("random", [round(lo + (hi - lo) * rng.random(), 6) for lo, hi in ranges])
    if edges:
        for vec in itertools.product(*[(lo, 0.5 * (lo + hi), hi) for lo, hi in ranges]):
            add("edge", list(vec))
    for tag, vec in extra or []:
        add(tag, vec)
    if oor:
        mids = [0.5 * (lo + hi) for lo, hi in ranges]
        for i, (lo, hi) in enumerate(ranges):
            for value in (lo - 0.1 * (hi - lo), hi + 0.1 * (hi - lo)):
                vec = list(mids)
                vec[i] = value
                add("oor", vec)
    return cases


def _json(value) -> str:
    return json.dumps(value, ensure_ascii=False)


def write_golden(
    suite: str,
    header: dict,
    inputs: list[str],
    outputs: list[str],
    cases: list[tuple[str, list[float], list[float | None]]],
    extra_case_fields: dict[str, list] | None = None,
) -> Path:
    """Write golden/<suite>.json. `header` keys are emitted in the given order, then inputs/outputs/cases.

    cases are (tag, in, out). Every number uses 17 significant digits; NaN becomes null.
    """
    lines = ["{", f'  "suite": {_json(suite)},']
    for key, value in header.items():
        if key == "tolerance":
            lines.append(f'  "tolerance": {value!r},')
        else:
            lines.append(f"  {_json(key)}: {_json(value)},")
    lines.append(f'  "inputs": {_json(inputs)},')
    lines.append(f'  "outputs": {_json(outputs)},')
    lines.append('  "cases": [')
    for index, (tag, vin, vout) in enumerate(cases):
        parts = [
            f'"in": [{", ".join(num(v) for v in vin)}]',
            f'"out": [{", ".join(num(v) for v in vout)}]',
        ]
        if extra_case_fields:
            for key, rows in extra_case_fields.items():
                parts.append(f'{_json(key)}: [{", ".join(num(v) for v in rows[index])}]')
        parts.append(f'"tag": {_json(tag)}')
        comma = "," if index + 1 < len(cases) else ""
        lines.append("    {" + ", ".join(parts) + "}" + comma)
    lines.append("  ]")
    lines.append("}")
    path = GOLDEN / f"{suite}.json"
    write_text(path, "\n".join(lines) + "\n")
    return path
