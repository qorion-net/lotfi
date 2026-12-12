# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.1.0] - 2026-12-12

First public release.

### Core library (`Lotfi` on NuGet: `net10.0`, `net8.0`, `netstandard2.1`)

- Mamdani, Takagi–Sugeno (constant and linear consequents) and Tsukamoto inference; a fluent `FuzzySystemBuilder`
  builds an immutable, thread-safe `FuzzySystem`.
- 18 membership-function shapes (FuzzyLite parameter order, optional height), Sugeno `Constant` and `Linear` terms,
  `Custom` delegates and user subclasses of `MembershipFunction`.
- 7 T-norms, 9 S-norms and 5 hedges with FuzzyLite definitions; custom operators and hedges.
- Rule language: `and`/`or` precedence, parentheses, hedges, weights, several consequents, Unicode names. Typed rule
  API (`RuleBuilder`). Errors give the rule, line and column and suggest close names.
- Exact defuzzification: centroid, bisector and mean/smallest/largest of maxima computed analytically from the
  piecewise-linear aggregated set (`Integration.Exact`; `Integration.Auto` by default). Smooth output terms use a
  deterministic adaptive interpolant; operators without an exact form fall back to sampling.
- Compatibility schemes: `Midpoint` (pyfuzzylite 8.0.6), `Riemann` (MATLAB R2026b `evalfis`; the Octave
  fuzzy-logic-toolkit 0.6.2 suites pass with it too), `Trapezoid` (scikit-fuzzy 0.5.0).
- Allocation-free span API with per-thread workspaces and a lock-free workspace pool. `Explain` traces every degree,
  activation and aggregated set; `PiecewiseLinear` exposes the exact set algebra.
- No dependencies; trimming and AOT analyzers clean on `net8.0`+; no reflection or run-time code generation (Unity
  IL2CPP).

### File formats

- Read and write FuzzyLite `.fll` (FuzzyLite 6 syntax, FuzzyLite 5 keys accepted) and MATLAB `.fis` (Mamdani and
  Sugeno): `FuzzySystem.FromFll`/`FromFis`/`Load`, `ToFll`/`ToFis`/`Save`.
- Imported models reproduce their source tool by default; a read option switches them to exact integration. A `.fis`
  model evaluates inputs outside their range as given, as MATLAB's `evalfis` does.
- A type-2 `.fis` file is rejected with a message that says so.
- Unsupported constructs are rejected with their line number. Settings a format cannot store become `# lotfi:` /
  `% lotfi:` comment directives, so written systems read back and evaluate identically (documented exception: the
  proposition order of `.fis` rules).

### Conformance

- 144 golden suites from pyfuzzylite 8.0.6, scikit-fuzzy 0.5.0, MATLAB R2026b Update 1 with Fuzzy Logic Toolbox 26.2
  and GNU Octave 11.3.0 with fuzzy-logic-toolkit 0.6.2, replayed by `tests/Lotfi.Conformance.Tests`; reviewed
  per-value exclusions in `conformance/deviations.json` (22 entries).
- The 68 MATLAB suites mirror the Octave suites and add every MATLAB membership function, operator and defuzzifier,
  `.fis` files written by MATLAB's `writeFIS`, and files written by Lotfi that MATLAB's `readfis` reads without a
  warning.
- 38 `lotfi-*` golden suites written by the C# reference to pin the C++ port.
- Independent brute-force validation of the exact mode; generated report `conformance/REPORT.md`.

### C++ core and Unreal plugin

- Header-only C++17 runtime (no exceptions, no RTTI, standard library only): reads `.fll` with the `# lotfi:`
  directives and evaluates with the C# library's semantics, including the exact pipeline. Tested against the shared
  golden files; standalone CMake project in `cpp/`.
- An editable model document and a `.fll` writer in the C++ core; the text is byte-identical to the C# writer's.
- Unreal Engine plugin: the `ULotfiSystem` asset with a `.fll` importer, the `ULotfiBrainComponent` for Blueprints,
  and `Explain` and variable introspection. Tested with Unreal Engine 5.8.4 on Windows (automation tests, the golden
  files in the Editor, a packaged Shipping build); the demo project `unreal/LotfiDemo` runs the NPC brain.
- Lotfi Model Editor for Unreal: an asset editor with term plots and drag handles, a rule list checked by the
  runtime's parser, live evaluation, undo, and creation of new models.

### Unity package `net.qorion.lotfi` 0.1.0

- The library as a prebuilt `netstandard2.1` assembly, a ScriptedImporter for `.fll`/`.fis` files,
  `FuzzySystemAsset`, the `FuzzyBrain` component, inspectors with live plots, helpers (`float` spans, `AnimationCurve`
  terms, plot outlines) and the NPC Brain sample. Tested with Unity 6000.3 on Windows (Editor, Mono and IL2CPP
  players). Details in `unity/net.qorion.lotfi/CHANGELOG.md`.
- Lotfi Model Editor for Unity: the same editor as in Unreal, as an editor window for `.fll` assets.

### Tooling and documentation

- Samples: `samples/Tipper` (the quick start) and `samples/NpcBrain` (the Unity sample's simulation as a console
  program).
- BenchmarkDotNet suite with an accuracy report and an opt-in comparison with other .NET fuzzy libraries.
- `tools/Lotfi.DocGen` renders the documentation figures with the library itself.
- Documentation in `docs/`, the design specification `docs/design/SPEC.md`, a Polish README.
- CI on Linux, Windows and macOS (.NET), GCC, Clang and MSVC (C++), and a Unity compile check; a release workflow
  that publishes to NuGet, GitHub Releases and the `upm` branch.

[Unreleased]: https://github.com/qorion-net/lotfi/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/qorion-net/lotfi/releases/tag/v0.1.0
