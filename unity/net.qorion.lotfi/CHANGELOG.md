# Changelog

All notable changes to this package are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this package adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.1.0]

### Added

- The Lotfi core library as a precompiled `netstandard2.1` assembly (`Runtime/Plugins/Lotfi.dll`), auto-referenced,
  for every platform including IL2CPP.
- `FuzzySystemAsset`: a fuzzy model stored as `.fll` or `.fis` text, compiled lazily into an immutable `FuzzySystem`,
  with compile errors and their line numbers available instead of exceptions.
- A ScriptedImporter that imports `.fll` (FuzzyLite) and `.fis` (MATLAB) files as `FuzzySystemAsset`s and reports
  problems with their line number. A `.fis` model behaves as in MATLAB R2026b: inputs outside a variable's range are
  evaluated as given (add `% lotfi: out-of-range Clamp` to an input section to clamp).
- `FuzzyBrain`: a component with named inputs and outputs, an allocation-free evaluation path, every-frame, interval or
  manual evaluation, a UnityEvent and a C# event after each evaluation, and the last `Explanation` on demand.
- Helpers: `float` span overloads of `Evaluate`, `Variable.InverseLerp`/`Lerp`, `AnimationCurve` to `Discrete`
  membership functions and back (`FuzzyCurves`), and outlines of membership functions and fuzzy sets for drawing
  (`FuzzyPlot`).
- Inspectors: a `FuzzySystemAsset` inspector that plots every variable and lists the rules, with a live "try it"
  section; a `FuzzyBrain` inspector with a live view of inputs, rule activations and outputs in Play Mode.
- The Lotfi Model Editor (`Window › Lotfi › Model Editor`, a double click on a `.fll` file, *Open in Lotfi Editor* in
  its inspector): an outline of inputs, outputs, rules and settings; a page per variable with a plot of its terms, drag
  handles and a table of named parameters; the rules with weights and activations; a live *Try it*. Every edit is
  checked by the library's reader and shown at its field in the library's words; renames rewrite the rules; Undo,
  Redo and the unsaved-changes prompt are the Editor's. Saving writes the library's `.fll` text (comments and
  `description` lines of a hand-written file are not kept, and the window says so first); `.fis` files open read-only
  with *Save as .fll*. **Assets › Create › Lotfi › Fuzzy Model** creates a minimal model. In its own editor assembly,
  `Lotfi.Unity.ModelEditor`.
- Sample "NPC Brain": an NPC that smoothly decides between attacking, circling and fleeing. A panel shows the inputs on
  their membership functions, the aggregated `aggression` set with its exact centroid, the rules that fire and
  `urgency`. Made for the Built-in pipeline and URP.
- EditMode and PlayMode tests (`Tests/`), run when the package is listed in `testables`.

### Tested

- Unity 6000.3.29f1 on Windows, with the repository's `unity/TestProject`: the package tests, the NPC Brain sample, and
  the conformance golden files (161 suites, 95 590 values, MATLAB R2026b's included) in the Editor, a Mono player and
  an IL2CPP player with managed stripping level High. All three are bit-identical to .NET 10, apart from the sign bit
  of NaN results under IL2CPP.
- The Model Editor in the same Editor: its document layer, a round trip of every `.fll` and `.fis` model of
  `conformance/models` (saved unchanged, each is exactly the library's text and evaluates bit-identically on a grid of
  inputs), and its window in an off-screen panel with the UI Test Framework.
