# Lotfi for Unity

Exact fuzzy logic for Unity: Mamdani, Sugeno and Tsukamoto inference with analytic defuzzification, a rule language,
and FuzzyLite (`.fll`) and MATLAB (`.fis`) models as assets. Mono and IL2CPP, no dependencies.

- `.fll` and `.fis` files import as `FuzzySystemAsset`s; errors show their line number.
- `FuzzyBrain` evaluates a model on a GameObject with named inputs and outputs, without allocating.
- The inspectors plot every membership function and, in Play Mode, every rule activation and the aggregated output
  set with its value.
- The Lotfi Model Editor edits `.fll` models in a window: variables, terms with drag handles, rules, operators, with
  every edit checked by the library and a live *Try it*.

## Install

The package includes the Lotfi core as a prebuilt `netstandard2.1` assembly.

**OpenUPM.** With the [OpenUPM CLI](https://openupm.com/docs/getting-started-cli.html), run this in the project
folder:

```text
openupm add net.qorion.lotfi
```

**Git URL.** In **Window › Package Manager**, choose **+ › Add package from git URL…** and enter:

```text
https://github.com/qorion-net/lotfi.git#upm
```

or add it to `Packages/manifest.json`:

```json
{
  "dependencies": {
    "net.qorion.lotfi": "https://github.com/qorion-net/lotfi.git#upm"
  }
}
```

The `upm` branch holds the latest release. To pin one, use the tag `#upm/v<version>` or the commit hash of that
release on the `upm` branch.

**Tarball.** Download `net.qorion.lotfi-<version>.tgz` from
[GitHub Releases](https://github.com/qorion-net/lotfi/releases) and choose **+ › Add package from tarball…**. The manifest
stores the file's path, so keep the file inside a shared project (for example next to `Packages`).

**Manual copy.** Extract the tarball and copy its `package` folder to `Packages/net.qorion.lotfi`; Unity treats it as an
embedded package. The repository's `unity/net.qorion.lotfi` folder is the package source and lacks
`Runtime/Plugins/Lotfi.dll` until `unity/build-package.ps1` builds it.

**Core only.** To use only the library from scripts (no importer, components or inspectors), install the `Lotfi`
NuGet package with [NuGetForUnity](https://github.com/GlitchEnzo/NuGetForUnity). Do not install both: that adds two
copies of `Lotfi.dll`.

## Quick start

1. Drop a model such as `npc-brain.fll` into `Assets`. Select it to see its variables and rules and try it with the
   sliders.
2. Add **Lotfi › Fuzzy Brain** to a GameObject and assign the model.
3. Set inputs and read outputs from a script:

```csharp
using Lotfi.Unity;
using UnityEngine;

public sealed class Guard : MonoBehaviour
{
    [SerializeField] private FuzzyBrain brain = null;
    [SerializeField] private Transform player = null;
    private int _distance, _aggression;

    private void Awake()
    {
        _distance = brain.FindInput("distance");      // cache indices once...
        _aggression = brain.FindOutput("aggression");
    }

    private void Update()
    {
        brain.SetInput(_distance, Vector3.Distance(transform.position, player.position));   // ...no allocations per frame
        brain.SetInput("health", 72f);                // or use names
    }

    private void LateUpdate()                         // the brain evaluates in Update, after default-order scripts
    {
        var aggression = brain.GetOutput(_aggression);
    }
}
```

The core API is available too: `FuzzySystem.Mamdani()…Build()`, `FuzzySystem.FromFll(text)`, and the
`Evaluate(ReadOnlySpan<double>, Span<double>, FuzzyWorkspace)` hot path.

## Model Editor

**Window › Lotfi › Model Editor**, a double click on a `.fll` file, or *Open in Lotfi Editor* in its inspector opens the
model in an editor window; **Assets › Create › Lotfi › Fuzzy Model** creates a new one. The outline lists the inputs,
outputs, rules and settings; a variable's page plots its terms (drag the handles, Ctrl snaps to 1/100 of the range)
and lists their parameters; *Try it* evaluates the model as you edit. Every edit is checked by the library and a
problem is shown at its field in the library's words; a model with a problem cannot be saved. Undo, redo and the
unsaved-changes prompt are the Editor's own.

Saving writes the text the library's `.fll` writer produces: comments, `description` lines and disabled rule blocks of
a hand-written file are not kept (the window says so before the first save). `.fis` files open read-only, with
*File › Save as .fll*. See the [manual](Documentation~/index.md#model-editor).

## Sample

**NPC Brain** (Package Manager › Lotfi › Samples › Import): an NPC that decides between attacking, circling and
fleeing, with a live panel of its inputs, the aggregated output set with its exact centroid, and the rules that fire.
Built-in pipeline and URP. Open `NpcBrainDemo.unity` and press Play.

## Documentation

- [Package manual](Documentation~/index.md): assets, importer, `FuzzyBrain`, helpers, inspectors, the Model Editor, IL2CPP.
- [Lotfi](https://github.com/qorion-net/lotfi): the library, the rule language and the file formats.

## Compatibility

| | |
|---|---|
| Unity | 6.3 LTS (6000.3) or newer. Tested with 6000.3.29f1; older versions are not supported |
| Platforms | All: the library is managed code. Tested in the Windows Editor and in Windows x64 players |
| Scripting backends | Mono and IL2CPP: no reflection, no run-time code generation; no `link.xml` needed with managed stripping level High |
| API compatibility level | .NET Standard 2.1 or .NET Framework |
| Render pipelines | Any: the package draws nothing at run time. The sample is made for the Built-in pipeline and URP; HDRP is not supported by the sample |
| Dependencies | None |

## Testing

The repository's [test project](https://github.com/qorion-net/lotfi/blob/main/unity/TestProject/README.md) runs
these with Unity 6000.3.29f1:

- The package's EditMode and PlayMode tests: importer, inspectors, `FuzzyBrain`, the allocation-free paths, threads,
  cultures, and the Model Editor (its document layer and its window in an off-screen panel).
- 161 golden suites of the conformance data (95 590 values from FuzzyLite, scikit-fuzzy, MATLAB R2026b, Octave and
  Lotfi itself) in the Editor, in a Mono player and in an IL2CPP player with managed stripping level High. The results
  are bit-identical to .NET 10, apart from the sign bit of NaN results under IL2CPP.
- The NPC Brain sample in the Built-in pipeline and URP; its decisions are bit-identical in the Editor and both
  players.
- Every `.fll` and `.fis` model of the conformance data opened in the Model Editor and saved unchanged: the text is
  what the library writes, and it evaluates bit-identically.


## License

[MIT](LICENSE.md)
