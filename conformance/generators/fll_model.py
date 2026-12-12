"""Tiny FuzzyLite Language (.fll) reader used by the scikit-fuzzy generator.

It exists so that the scikit-fuzzy pipeline is driven from the very same model files as every other
tool (the model cannot drift), and so that the generators can read variable ranges without needing
a particular reference library. It understands exactly the subset of FLL used by the models in
../models and raises on anything else.
"""
from __future__ import annotations

import re
from dataclasses import dataclass, field
from pathlib import Path

from common import read_text

HEDGES = {"not", "very", "somewhat", "extremely", "seldom"}


@dataclass
class Term:
    name: str
    kind: str
    params: list[float]


@dataclass
class Variable:
    name: str
    lo: float
    hi: float
    lock_range: bool = False
    terms: list[Term] = field(default_factory=list)
    # output only
    default: float = float("nan")
    aggregation: str = "none"
    defuzzifier: str = ""
    resolution: int | None = None

    def term(self, name: str) -> Term:
        for t in self.terms:
            if t.name == name:
                return t
        raise KeyError(name)


@dataclass
class Proposition:
    variable: str
    hedges: list[str]
    term: str


@dataclass
class Operator:
    op: str  # "and" | "or"
    left: object
    right: object


@dataclass
class Rule:
    text: str
    antecedent: object
    consequents: list[Proposition]
    weight: float


@dataclass
class Model:
    name: str
    inputs: list[Variable]
    outputs: list[Variable]
    conjunction: str
    disjunction: str
    implication: str
    activation: str
    rules: list[Rule]

    def input(self, name: str) -> Variable:
        return next(v for v in self.inputs if v.name == name)

    def output(self, name: str) -> Variable:
        return next(v for v in self.outputs if v.name == name)


def _float(text: str) -> float:
    return float("nan") if text == "nan" else float(text)


def parse_rule(text: str) -> Rule:
    """if <antecedent> then <consequents> [with w]; 'and' binds tighter than 'or'; parentheses allowed."""
    tokens = re.findall(r"\(|\)|[^\s()]+", text)
    pos = 0

    def peek() -> str | None:
        return tokens[pos] if pos < len(tokens) else None

    def take() -> str:
        nonlocal pos
        pos += 1
        return tokens[pos - 1]

    def proposition() -> Proposition:
        variable = take()
        if take() != "is":
            raise ValueError(f"expected 'is' in rule: {text}")
        hedges = []
        while peek() in HEDGES:
            hedges.append(take())
        return Proposition(variable, hedges, take())

    def primary():
        if peek() == "(":
            take()
            node = or_expr()
            if take() != ")":
                raise ValueError(f"missing ')' in rule: {text}")
            return node
        return proposition()

    def and_expr():
        node = primary()
        while peek() == "and":
            take()
            node = Operator("and", node, primary())
        return node

    def or_expr():
        node = and_expr()
        while peek() == "or":
            take()
            node = Operator("or", node, and_expr())
        return node

    if take() != "if":
        raise ValueError(f"rule must start with 'if': {text}")
    antecedent = or_expr()
    if take() != "then":
        raise ValueError(f"expected 'then' in rule: {text}")
    consequents = []
    while True:
        variable = take()
        if take() != "is":
            raise ValueError(f"expected 'is' in consequent: {text}")
        consequents.append(Proposition(variable, [], take()))
        if peek() == "and":
            take()
            continue
        break
    weight = 1.0
    if peek() == "with":
        take()
        weight = float(take())
    if peek() is not None:
        raise ValueError(f"trailing tokens in rule: {text}")
    return Rule(text, antecedent, consequents, weight)


def read_fll(path: Path) -> Model:
    name = ""
    inputs: list[Variable] = []
    outputs: list[Variable] = []
    block = {}
    rules: list[Rule] = []
    current: Variable | None = None
    for raw in read_text(path).split("\n"):
        line = raw.split("#", 1)[0].strip()
        if not line:
            continue
        key, _, value = line.partition(":")
        key, value = key.strip(), value.strip()
        if key == "Engine":
            name = value
        elif key == "InputVariable":
            current = Variable(value, 0.0, 0.0)
            inputs.append(current)
        elif key == "OutputVariable":
            current = Variable(value, 0.0, 0.0)
            outputs.append(current)
        elif key == "RuleBlock":
            current = None
        elif key == "range" and current is not None:
            lo, hi = value.split()
            current.lo, current.hi = float(lo), float(hi)
        elif key == "lock-range" and current is not None:
            current.lock_range = value == "true"
        elif key == "default" and current is not None:
            current.default = _float(value)
        elif key == "aggregation" and current is not None:
            current.aggregation = value
        elif key == "defuzzifier" and current is not None:
            parts = value.split()
            current.defuzzifier = parts[0]
            current.resolution = int(parts[1]) if len(parts) > 1 else None
        elif key == "term" and current is not None:
            parts = value.split()
            current.terms.append(Term(parts[0], parts[1], [_float(p) for p in parts[2:]]))
        elif key in ("conjunction", "disjunction", "implication", "activation"):
            block[key] = value
        elif key == "rule":
            rules.append(parse_rule(value))
        elif key in ("description", "enabled", "lock-previous"):
            pass
        else:
            raise ValueError(f"unsupported FLL line in {path.name}: {raw!r}")
    return Model(
        name, inputs, outputs,
        block.get("conjunction", ""), block.get("disjunction", ""),
        block.get("implication", ""), block.get("activation", ""), rules,
    )
