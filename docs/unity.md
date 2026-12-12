# Unity

The `net.qorion.lotfi` package: Mono and IL2CPP, no dependencies. Its
[README](../unity/net.qorion.lotfi/README.md) (install, quick start, status) and
[manual](../unity/net.qorion.lotfi/Documentation~/index.md) ship inside the package.

**Status:** tested with Unity 6000.3.29f1 on Windows, in the Editor and in Mono and IL2CPP players; older versions
are not supported. Details: [package README](../unity/net.qorion.lotfi/README.md#compatibility).

## Contents

| Part | What it does |
|---|---|
| `Runtime/Plugins/Lotfi.dll` | The library as a prebuilt `netstandard2.1` assembly: the whole API of this documentation |
| Importer | `.fll` and `.fis` files import as `FuzzySystemAsset`s; a file with an error still imports and reports the line. *Integration Mode*: *As Written*, *Auto* or *Exact*, unless the file has a `lotfi: integration` [directive](file-formats.md#directives) |
| `FuzzyBrain` | Evaluates a model on a GameObject (every frame, on an interval or manually); named or indexed inputs and outputs, allocation-free, a UnityEvent after each evaluation, the last `Explanation` on demand |
| Inspectors | Plot every membership function, with *Try it* sliders; in Play Mode the `FuzzyBrain` inspector shows rule activations and aggregated sets live |
| Model Editor | A window that edits `.fll` models (variables, terms with drag handles, rules, operators) with a live *Try it*; every edit is checked by the library's reader, saving writes the library's `.fll` text; `.fis` opens read-only ([design](design/EDITOR.md), [manual](../unity/net.qorion.lotfi/Documentation~/index.md#model-editor)) |
| Helpers | `float` span overloads, `AnimationCurve` ↔ `Discrete` (`FuzzyCurves`), outlines for drawing (`FuzzyPlot`) |
| NPC Brain sample | An NPC that decides between attacking, circling and fleeing, with a live panel of its inputs, the aggregated output set with its exact centroid and the rules that fire; builds its scene from primitives at run time; checked in the Built-in pipeline and URP |

## Install

Git URL, tarball or NuGetForUnity: [package README](../unity/net.qorion.lotfi/README.md#install).
`unity/net.qorion.lotfi` in this repository is the package source; it lacks `Lotfi.dll` until
`unity/build-package.ps1` builds it.

## Contributors

- `unity/CompileCheck` has one project per assembly definition and compiles the package's files as Unity would:
  `dotnet build unity/CompileCheck/Lotfi.Unity.CompileCheck.csproj`, plus `-p:UnityProfile=Player` for the player
  profile.
- `unity/tools/Update-UnityMeta.ps1 -Check` verifies the `.meta` files.
- `unity/build-package.ps1` stages the package and its tarball.

CI runs all three. [`unity/TestProject`](../unity/TestProject/README.md) needs a Unity installation and license and
runs by hand: the package's EditMode and PlayMode tests, the golden files of `conformance/` through Unity's Mono (161
of 182 suites, 95 590 values: all but those with deviation entries or marked informational, MATLAB R2026b's included),
the NPC Brain sample, Windows players (Mono, and IL2CPP with managed stripping level High) that replay the golden
files and the sample and compare bit for bit with the Editor (`unity/tools/Compare-SelfCheck.ps1`), and the Model
Editor's round trip of every model in `conformance/models`. See [Architecture](architecture.md).
