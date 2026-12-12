# Lotfi documentation

Start with the project [README](../README.md).

## Guides

| Page | Contents |
|---|---|
| [Getting started](getting-started.md) | Install, build and evaluate a system, explain a result, load a file |
| [Concepts](concepts.md) | Fuzzy sets, variables, rules, inference and defuzzification on one example |

## Reference

| Page | Contents |
|---|---|
| [Membership functions](membership-functions.md) | Every term type: formula, parameters, `.fll`/`.fis` names, exactness, custom shapes |
| [Rule language](rule-language.md) | Grammar, precedence, hedges, weights, typed rules, errors, limits |
| [Inference](inference.md) | Mamdani, Sugeno and Tsukamoto semantics, defaults, operators, NaN and out-of-range inputs |
| [Defuzzification](defuzzification.md) | Exact pipeline, adaptive interpolation, compatibility schemes, maxima |
| [File formats](file-formats.md) | `.fll` and `.fis`: supported and rejected constructs, fidelity, directives, round trips |
| [Performance](performance.md) | Allocation-free path, workspaces and threads, measurements |
| [Diagnostics](diagnostics.md) | `Explain` and the exceptions |
| [Conformance](conformance.md) | What is checked against which tool, what is not claimed, the deviation list |

## Engines

| Page | Contents |
|---|---|
| [Unity](unity.md) | The `net.qorion.lotfi` package |
| [Unreal and C++](unreal.md) | The header-only C++17 core and the Unreal plugin |

## Contributors

| Page | Contents |
|---|---|
| [Architecture](architecture.md) | Project map, library structure, C# and C++, build and test matrix |
| [Design specification](design/SPEC.md) | The behavioural contract for the code and the C++ port |
| [CONTRIBUTING.md](../CONTRIBUTING.md) | Prerequisites, conventions, conformance goldens, pull requests |

Also: [conformance report](../conformance/REPORT.md) · [benchmarks](../benchmarks/README.md) ·
[NpcBrain sample](../samples/NpcBrain/README.md) · [Unity package manual](../unity/net.qorion.lotfi/Documentation~/index.md) ·
[Unreal plugin README](../unreal/README.md)
