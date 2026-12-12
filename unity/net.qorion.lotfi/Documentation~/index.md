# Lotfi for Unity: manual

- [Concepts in one minute](#concepts-in-one-minute)
- [Importing .fll and .fis files](#importing-fll-and-fis-files)
- [Fuzzy System assets](#fuzzy-system-assets)
- [FuzzyBrain](#fuzzybrain)
- [Scripting without the component](#scripting-without-the-component)
- [Helpers](#helpers)
- [Inspectors](#inspectors)
- [Model Editor](#model-editor)
- [Performance, threads and IL2CPP](#performance-threads-and-il2cpp)
- [Tests](#tests)
- [Troubleshooting](#troubleshooting)

## Concepts in one minute

A fuzzy system maps numeric inputs to numeric outputs through rules:

```text
if health is critical then aggression is flee
if health is healthy and threat is not strong then aggression is attack
```

- Each input variable has *terms* (`critical`, `hurt`, `healthy`) defined by membership functions; a value belongs to
  each term to a degree between 0 and 1.
- Each rule fires with the degree of its condition; the conclusions combine into one aggregated fuzzy set per output.
- That set is *defuzzified* into a number, for example its centroid. For piecewise-linear terms (triangles,
  trapezoids, …) Lotfi computes the centroid exactly, without sampling.

## Importing .fll and .fis files

Drop a FuzzyLite Language (`.fll`) or MATLAB Fuzzy Logic Toolbox (`.fis`) file into `Assets`. The package's
ScriptedImporter turns it into a [Fuzzy System asset](#fuzzy-system-assets) to assign to a [FuzzyBrain](#fuzzybrain)
or load with `Resources.Load<FuzzySystemAsset>`.

- A file that does not compile is still imported. The Console and the inspector show the problem with its line number
  when it has one (`Line 12: unknown term 'helthy' for variable 'health'. Did you mean 'healthy'?`).
- **Integration Mode** (import settings):
  - *As Written* reproduces the source tool: FuzzyLite samples `Centroid 100` at 100 midpoints, MATLAB at 101 points,
    unless the file contains a `lotfi: integration` directive.
  - *Auto* defuzzifies piecewise-linear outputs exactly and approximates smooth ones finely.
  - *Exact* requires exact integration and reports an error otherwise.
- A `.fll` file can set this itself with a comment line in an output section: `# lotfi: integration Auto`.
- **Inputs outside a variable's range** follow the source tool: `.fll` inputs are clamped when the variable has
  `lock-range: true`, `.fis` inputs are evaluated at the given value, as MATLAB does. A comment line in an input section
  sets it explicitly: `# lotfi: out-of-range Clamp` (`.fll`) or `% lotfi: out-of-range Clamp` (`.fis`), with `Clamp`,
  `Allow` or `Throw` ([directives](https://github.com/qorion-net/lotfi/blob/main/docs/file-formats.md#directives)).
- From an editor script: `var importer = (FuzzyModelImporter)AssetImporter.GetAtPath(path);`
  `importer.IntegrationMode = FuzzyIntegrationMode.Auto; importer.SaveAndReimport();`.
- Unsupported features (for example FuzzyLite's `Function` terms or MATLAB custom functions) are reported, never
  silently changed.

## Fuzzy System assets

`FuzzySystemAsset` is a ScriptableObject holding the model text and its format. Create one by importing a file, with
**Assets › Create › Lotfi › Fuzzy System** (it starts with a small example model), or at run time:

```csharp
var asset = FuzzySystemAsset.Create(text, FuzzyModelFormat.Fll, FuzzyIntegrationMode.Auto);
```

The text is compiled into an immutable `FuzzySystem` on first use and cached until the text changes:

```csharp
if (asset.TryGetSystem(out var system))
{
    var result = system.Evaluate(("health", 40.0), ("distance", 3.0), ("threat", 80.0));
    Debug.Log(result["aggression"]);
}
else
{
    Debug.LogError($"Line {asset.ErrorLine}: {asset.Error}");
}
```

- `asset.System` returns the system or throws `InvalidOperationException` with the error.
- Loading an invalid asset never throws.
- The compiled system is not serialized; it is rebuilt after a domain reload.

## FuzzyBrain

**Add Component › Lotfi › Fuzzy Brain** runs a model on a GameObject.

| Setting | Meaning |
|---|---|
| Model | An imported `.fll`/`.fis` file or a Fuzzy System asset. |
| Update Mode | *Every Frame* or *Interval* evaluate in `Update` (execution order 100, after scripts with the default order); *Manual* waits for `Evaluate()`. |
| Interval, Unscaled Time | Seconds between evaluations in *Interval* mode, in scaled or unscaled time. |
| Initial Inputs | Input values used until a script sets them (a slider per input in the inspector). Inputs without a value start at the middle of their range. |
| Evaluated | A UnityEvent invoked after every evaluation with the brain as argument. |

```csharp
brain.SetInput("health", 72f);                 // by name (a dictionary lookup, no allocation)
var threat = brain.FindInput("threat");        // or cache an index once...
brain.SetInput(threat, 55f);                   // ...and use it every frame
brain.Evaluate();                              // in Manual mode
var aggression = brain.GetOutput("aggression");
brain.Evaluated += b => Debug.Log(b.GetOutput("urgency"));
var trace = brain.ExplainLastEvaluation();     // degrees, rule activations, aggregated sets (allocates)
```

- Outputs are NaN until the first evaluation and while the model is missing or invalid; `Evaluate()` then logs the
  problem once and does nothing. `IsReady` tells whether the model compiles.
- An unknown input or output name throws `ArgumentException` listing the available names.
- `InputValues` and `OutputValues` expose the current values in declared order as `ReadOnlySpan<double>`; `SetInput`
  and the spans also accept `double`.
- Changing `Model` rebinds the brain; inputs keep their values where the names match.

## Scripting without the component

All of Lotfi is available from any script, including building systems in code:

```csharp
using Lotfi;

var system = FuzzySystem.Mamdani()
    .Input("distance", 0, 30, v => v
        .Trapezoid("close", 0, 0, 2, 6)
        .Triangle("near", 3, 8, 14)
        .Trapezoid("far", 10, 18, 30, 30))
    .Output("alertness", 0, 1, v => v
        .Triangle("low", 0, 0, 0.5)
        .Triangle("high", 0.5, 1, 1))
    .Rules(@"
        if distance is close then alertness is high
        if distance is far then alertness is low")
    .Build();

var workspace = system.CreateWorkspace();      // one per thread
var inputs = new double[1];
var outputs = new double[1];
inputs[0] = 4.5;
system.Evaluate(inputs, outputs, workspace);   // no allocation
```

The [Lotfi documentation](https://github.com/qorion-net/lotfi) covers the rule language, membership functions,
operators, defuzzifiers and file formats.

## Helpers

| Helper | What it does |
|---|---|
| `system.Evaluate(ReadOnlySpan<float>, Span<float>[, workspace])` | Evaluates with `float` spans, without allocating. |
| `result.GetFloat("tip")` | Reads a `FuzzyResult` value as `float`. |
| `variable.InverseLerp(x)`, `variable.Lerp(t)` | Maps values to and from a variable's range, like `Mathf`. |
| `FuzzyCurves.ToDiscrete(curve, min, max, samples)` | Turns an `AnimationCurve` into a `Discrete` membership function (piecewise-linear, so it stays exact). |
| `builder.Curve("name", curve)` | Adds a curve-shaped term inside `.Input(…)`/`.Output(…)`. |
| `function.ToAnimationCurve(min, max)` | Shows any membership function as an `AnimationCurve`; jumps (for example a `Rectangle`'s edges) stay jumps. |
| `FuzzyPlot.TryGetOutline`, `FuzzyPlot.GetOutline`, `FuzzyPlot.Sample` | Points of a membership function or an aggregated set for drawing (exact breakpoints where possible; `Sample` writes into a span without allocating). |

## Inspectors

- **Fuzzy System asset** (select an imported file or an asset): the compile error with its line, or the system's
  summary, every input's membership functions, the rules and the outputs. *Try it* has a slider per input; the plots
  show each term's degree, every rule's activation and each output's aggregated set with the value marked. The
  sliders do not modify the asset.
- **Fuzzy Brain**: in Edit Mode, sliders for the initial inputs; in Play Mode, a live view of the current inputs, rule
  activations and outputs, repainted whenever the brain evaluates or its inputs change. Moving a slider in Play Mode sets
  that input.

## Model Editor

A window for creating and editing `.fll` models without writing text, while seeing what the model computes.

**Opening.** Double-click a `.fll` or `.fis` file, press *Open in Lotfi Editor* in its inspector, or use
**Window › Lotfi › Model Editor** and pick a model. **Assets › Create › Lotfi › Fuzzy Model** creates a `.fll` file with
a minimal model (one input and one output with two terms each, one rule) and opens it. A file that does not parse opens
as an error page with the library's message, the line and column, and buttons to open the text externally and to
reload it.

**Layout.** The toolbar shows the file, *Save*, *Revert*, the status (*Valid* or the number of problems; its menu lists
them and selects the field of each) and a *File* menu (open as text, show in Project, save as `.fll`). Below, three
columns:

| Column | Contents |
|---|---|
| Outline | Inputs, outputs, *Rules* and *Settings*. Add variables with + or the context menu, rename with F2 or a slow double click, drag to reorder within inputs or outputs. |
| Page | *Variable*: name, range; inputs: what happens out of range; outputs: defuzzifier, default value, lock range. A plot of the terms (the selected one thicker, with drag handles) and a table: name, type, the type's parameters by name, height. *Rules*: one row per rule in the rule language, its weight, its activation at the *Try it* inputs. *Settings*: the engine name, the operators, the aggregation and integration of the outputs. |
| Try it | A slider per input; per output its value and its aggregated set (Mamdani) or weighted consequents (Sugeno, Tsukamoto) with a line at the result; the rules that fire, strongest first. It evaluates the last valid model. |

**Editing.**

- Handles: one per breakpoint of a Triangle, Trapezoid, Ramp or Rectangle; centre and width of a Gaussian or Bell.
  Neighbours keep a term valid (a ≤ b ≤ c); hold Ctrl to snap to 1/100 of the range. Click a curve to select its term.
  Other types are edited in the table.
- *Add Term* puts a triangle (a Constant or Ramp in a Sugeno or Tsukamoto output) in the widest gap between the terms.
- Renaming a variable or term rewrites the rules that use it, once the new name is a valid identifier that no other
  item uses. Removing one leaves its rules in place, with the parser's message. Adding, removing or reordering inputs
  keeps the coefficients of Sugeno `Linear` terms in step.
- Rules are typed in the library's rule language; a trailing `with 0.5` moves into the weight. Enter in the last row
  adds a row.
- Keyboard: Ctrl+S saves, Delete removes the selected term, rule or variable, F2 renames; Undo and Redo use the
  Editor's history (a drag is one step).

**Checking.** After every edit the model is written as `.fll` text and read by the library, as when a file is
imported. Each problem is shown at the field that caused it, in the message the library gives for the file (for a rule,
with a caret under the position). While the model has problems, *Save* is unavailable and *Try it* shows the last valid
model.

**Saving.** *Save* writes the text the library's `.fll` writer produces and reimports the file; line endings (LF or
CRLF) are kept. A model saved without changes evaluates exactly as before. Unsaved changes are marked on the tab and
offered for saving when the window closes.

**Limits.**

- Comments, `description` lines and disabled rule blocks of a hand-written file are not part of the model and are not
  written; several rule blocks become one. The window lists what a save would drop before the first save and asks
  once.
- `.fis` files open read-only; *File › Save as .fll* writes an editable copy (names that are not identifiers keep their
  converted form).
- The import setting *Integration Mode* of a file is not part of the file: the editor shows the model as written, and
  its Settings page notes when the import setting replaces the integration.
- Not included: a response-surface view, rule completion, a graph view of the rules.

## Performance, threads and IL2CPP

- `FuzzyBrain.Evaluate` and the span overloads of `FuzzySystem.Evaluate` allocate nothing at steady state. Name-based
  `SetInput`/`GetOutput` do a dictionary lookup; in hot loops cache indices with `FindInput`/`FindOutput`.
  `ExplainLastEvaluation`, `FuzzySystem.Explain` and the overloads that return a `FuzzyResult` allocate.
- A compiled `FuzzySystem` is immutable and thread-safe. Give each thread (or job) its own `FuzzyWorkspace`, or use the
  workspace-less span overload, which rents one from an internal lock-free pool. Unity objects (the asset and the
  component) belong to the main thread.
- The core library uses no reflection, `dynamic` or run-time code generation, so IL2CPP and code stripping need no
  `link.xml`. An IL2CPP player with managed stripping level High gives the same results as the Editor, bit for bit.

## Tests

The package has EditMode tests (importer, inspectors, the Model Editor's document and window) and PlayMode tests
(`FuzzySystemAsset`, `FuzzyBrain`, allocations, threads, cultures, helpers). To run them in the Test Runner, add the
package to `testables` in `Packages/manifest.json`:

```json
"testables": [ "net.qorion.lotfi" ]
```

The tests that draw the inspectors and the Model Editor need the UI Test Framework package
(`com.unity.ui.test-framework`, Unity 6000.3 or newer); without it they are not compiled. Some tests create and delete
files in `Assets/LotfiImporterTests`, `Assets/LotfiInspectorTests`, `Assets/LotfiModelEditorTests` and, when the package
is local or embedded, its `Tests/Editor` folder.

## Troubleshooting

| Symptom | Cause |
|---|---|
| `.fll`/`.fis` files show as plain files | The package's editor assembly did not compile, or another package claims the extension. Check the Console. |
| "The type or namespace name 'Lotfi' could not be found" in your asmdef | Add `Lotfi.dll` to *Assembly References* (with *Override References*), or reference `Lotfi.Unity` for the components. |
| Duplicate `Lotfi.dll` | Lotfi is installed twice (for example also through NuGetForUnity); keep one. |
| Outputs are NaN | No evaluation yet, the model is invalid, an input is NaN, or no rule fired and the output's `default:` is `nan`. |
