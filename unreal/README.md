# Lotfi for Unreal Engine

Fuzzy logic for Unreal Engine 5. Write a model once as a FuzzyLite Language (`.fll`) file and evaluate it in Unreal
with the same numbers as the Lotfi .NET library and the Unity package.

| Layer | What |
|---|---|
| C++ core (`Source/Lotfi/Public/lotfi/*.hpp`) | Header-only C++17 runtime: reads `.fll` text, compiles it into an immutable engine, evaluates it; an editable model document with a `.fll` writer. Standard library only, no exceptions or RTTI, no Unreal dependency, so it also works on its own ([The C++ core](#the-c-core)) |
| Unreal wrappers | The `ULotfiSystem` asset, the `ULotfiBrainComponent` actor component, an editor importer for `.fll` files, the [Lotfi Model Editor](#the-lotfi-model-editor) |
| [`LotfiDemo`](LotfiDemo/README.md) | Demo and test project: an NPC demo, the golden suites in the engine, a self-check for packaged builds |

## Compatibility

| | |
|---|---|
| Tested | Unreal Engine 5.8.4 on Windows (Win64, Visual Studio 2022 with MSVC 14.44): the Editor, Development and Shipping game targets, and a packaged Shipping build |
| Not supported | Unreal Engine 5.7 and older |
| Not tested | Linux, macOS, consoles and mobile; the Clang toolchain in Unreal |
| C++ core on its own | GCC 14 and Clang 18 (libstdc++ and libc++, C++17 and C++20, AddressSanitizer and UndefinedBehaviorSanitizer), MSVC 14.44 |

The core needs precise floating point: its tests fail with `/fp:fast`, so the `Lotfi` module requests
`FPSemanticsMode.Precise`. What the tests cover is listed under [Tests](#tests).

## Installation

1. Download `Lotfi-Unreal-<version>.zip` from [GitHub Releases](https://github.com/qorion-net/lotfi/releases) and
   extract it into your project's `Plugins` folder (or copy `unreal/Lotfi` from the repository), giving
   `<Project>/Plugins/Lotfi/Lotfi.uplugin`.
2. The project must be a C++ project for Unreal to compile the plugin. A Blueprint-only project becomes one when you
   add any C++ class (Tools > New C++ Class).
3. Regenerate the project files (right-click the `.uproject` > Generate Visual Studio project files), build the editor
   target and start the editor. A plugin in the project's `Plugins` folder is enabled by default (check in Edit >
   Plugins).

Modules that use the plugin add `"Lotfi"` to their dependencies in `<Module>.Build.cs`:

```csharp
PublicDependencyModuleNames.AddRange(new string[] { "Core", "CoreUObject", "Engine", "Lotfi" });
```

That is enough for `ULotfiSystem` and `ULotfiBrainComponent`, whatever the module's floating-point settings: the demo's
game module uses them and compiles with `/fp:fast`. A module that also calls the C++ core directly
(`#include "LotfiCore.h"`, see the end of the C++ example) must compile with precise floating point, like the `Lotfi`
module; otherwise `LotfiCore.h` stops the build with an error that says so:

```csharp
FPSemantics = FPSemanticsMode.Precise; // game targets default to /fp:fast, which breaks the core's arithmetic
```

- Unreal Engine 5.8 compiles game targets with MSVC `/fp:fast` by default. With `BuildSettingsVersion.V7`, its default
  for 5.8, editor targets use `/fp:precise`; with earlier settings versions, `/fp:fast` as well.
- No precompiled-header setting is needed. UnrealBuildTool 5.8 builds a shared PCH variant with the module's
  floating-point semantics.

## Importing a model

Drag a `.fll` file into the Content Browser. It becomes a **Lotfi Fuzzy System** asset (`ULotfiSystem`) whose `Source`
property holds the model text; right-click > Reimport after editing the file. To start from scratch, use Add > Lotfi >
Fuzzy Model, which creates a small valid model and opens it in the [Lotfi Model Editor](#the-lotfi-model-editor); a
plain asset also comes from Miscellaneous > Data Asset > Lotfi System, with the model pasted into `Source`.


A model with errors still imports, with a warning in the Output Log (category `LogLotfi`) naming the line and column.
Models compile lazily, on first use and after every change; until the file is fixed and reimported, `GetLastError`
returns the same message.

`Integration` selects how Mamdani outputs are defuzzified:

| Integration | Meaning |
|---|---|
| From File (default) | Reproduces FuzzyLite: `defuzzifier: Centroid 100` samples 100 midpoints, a defuzzifier without a number samples 1000. A Lotfi directive in the file (`# lotfi: integration Auto`, written by the C# library) takes precedence. |
| Automatic | Exact analytic integration whenever the operators allow it (Minimum, AlgebraicProduct or BoundedDifference implication; Maximum, BoundedSum or UnboundedSum aggregation). Smooth output terms such as Gaussian are first replaced by a deterministic adaptive piecewise-linear interpolant, identical to the C# library's (within 2^-18 of the term's height at its probe points); other operators fall back to 1024-sample midpoint integration. The default of the C# library. |
| Exact | Exact integration only: the model fails to compile when it is not exactly integrable. |

The quick-start tipper of the .NET README at service 3 and food 8 gives 18.005873 with From File and `Centroid`, and
18.0059 (18.005890519277806) with Automatic or Exact.

## The Lotfi Model Editor

An asset editor for creating and editing a model without writing text, while it shows what the model computes. It
follows [docs/design/EDITOR.md](../docs/design/EDITOR.md). Double-click a Lotfi Fuzzy System asset to open it (or use
**Open in Lotfi Model Editor** in the asset's details panel); Add > Lotfi > Fuzzy Model creates one input, one output,
two triangles each and one rule, and opens it.

| Part | What |
|---|---|
| Toolbar | The model's name, **Apply**, **Revert**, **Export .fll...** and the status: *Valid*, or the number of problems, whose menu lists them; a click selects the element |
| Outline (tab) | Inputs, outputs, *Rules (n)*, *Settings*. *Add* and the context menu add variables (with two terms, named `input`, `input2`, ...); F2 or a slow double click renames; drag a variable to reorder |
| Detail (tab) | A variable: name, range; inputs: out-of-range policy (Clamp is `lock-range: true`, Throw is the directive `# lotfi: out-of-range Throw`); outputs: defuzzifier, default (`nan` allowed), lock range. Then a plot of its terms and the terms table: colour, name, type (all 20 types of the reader), the type's named parameters, height. *Rules*: one row per rule with its text, weight and activation for the Try-it inputs. *Settings*: name, the inference the outputs imply, conjunction, disjunction, implication, aggregation and integration of all outputs |
| Try It (tab) | A slider and a number field per input; per output its value (marked when it is the default) and the term outlines, with the aggregated set of a Mamdani output and a line at the result; the rules that fire, strongest first |

- **Every change is checked by the runtime.** The working copy is written with the core's `.fll` writer and read back
  with the runtime's reader and compiler after each change. A problem is shown at its field, in the runtime's words: a
  rule that does not parse or names an unknown term shows the message under the row and the offending token in red;
  every broken rule is reported, not only the first. Try It keeps showing the last valid state.
- **Plot handles.** Triangle, trapezoid, ramp and rectangle terms have a handle per finite breakpoint; Gaussian and bell
  terms a centre and a width handle. A drag moves the parameter horizontally within its neighbours (a <= b <= c; a ramp
  keeps its direction; a width stays positive); Ctrl snaps to 1/100 of the range. One drag is one undo step. Clicking
  a curve selects its term. Other types are edited in the table.
- **Edits.** *Add term* puts a triangle (a Constant for a Takagi-Sugeno output, a ramp for a Tsukamoto output) into the
  widest gap between the existing terms' peaks and starts renaming it. Renaming a variable or term rewrites the rules
  that use it, token by token (`healthy` is not touched by renaming `health`; hedged and negated uses are). Removing one
  leaves the rules that use it in place, marked as naming something unknown. A rule text that parses is stored in the
  library's canonical form (lower-case keywords, no redundant parentheses); `with w` in it sets the weight. Enter in
  the last rule adds a row; Delete removes the selected term, rule or variable; F2 renames.
- **Apply and Save.** *Apply* writes the working copy into the asset's `Source` (one undoable transaction; the asset is
  then modified). Save (Ctrl+S) applies and saves the asset. Both are unavailable while the model has problems.
  *Revert* reads the asset's model again (undoable). Every edit is an editor transaction: Ctrl+Z and Ctrl+Y work on the
  working copy, states with problems included. A tab with changes that are not applied shows `*`; closing it asks.
- **Opening.** A text that the runtime's reader rejects opens as an error page with the message, its line and column
  and the line itself, *Open Text Externally* (the import source file, or the asset's text written to
  `Saved/Lotfi/<asset>.fll` and recorded as the source file) and *Reimport and Reload*. A rule that does not parse does
  not need the error page: it opens as a broken rule.

Limits:

- **What the text loses.** The editor writes the model in the library's layout, as the C# library's `ToFll` does:
  comments other than Lotfi directives, `description:` lines and disabled rule blocks are not kept; several rule
  blocks become one block named after the inference (`RuleBlock: mamdani`); numbers are written in their shortest
  exact form. Before the first Apply of a text that has any of the dropped parts, the editor lists them and asks. The
  model itself, and therefore every evaluation, is kept: an unchanged model written by the editor evaluates bit for bit
  like the original (checked on every conformance model and on the NPC brain in the engine).
- Discrete terms: their points are edited in the table, but points are not added or removed there.
- Validation runs after every change, synchronously; a model with very large sampling resolutions
  (`Centroid 1000000`) is compiled again on every drag step.
- Try It evaluates with the asset's *Integration* setting, as the game does. When that setting cannot compile the
  model (Exact with a model that is not exactly integrable), Try It says so; Apply is still possible.
- Unreal Engine 5.8 ships the dark editor theme only; the plots' colours for a custom light theme are untested.

## Blueprint walkthrough

With the **Lotfi Brain** component:

1. Select your NPC Blueprint, Add Component > Lotfi Brain, and set its **System** to the imported asset.
2. Each time the NPC thinks (on a timer, or in Event Tick), call **Set Input** once per input variable, for example
   `Set Input (Name: health, Value: Current Health)`, `Set Input (Name: distance, Value: Distance To Player)` and
   `Set Input (Name: threat, Value: Threat Level)`.
3. Call **Evaluate**. It returns false when something is wrong (an input was never set, an unknown name, an invalid
   model); **Get Last Error** says what, and the same message is logged.
4. Read the results with **Get Output (Name: aggression)**.

- Inputs keep their values between evaluations; set only the ones that changed.
- Without a component, call **Evaluate** on the `Lotfi System` asset with a map of input values (`Name` -> value); it
  fills a map with every output.
- **Create Lotfi System From String** builds a system at run time from `.fll` text (for example downloaded or
  generated). Keep the returned object in a variable so that it is not garbage collected.
- Blueprint variable names are `FName`s and compare without case: `Health` finds the variable `health`. A model whose
  variable names differ only in case logs a warning; use the index-based C++ API for such models.

## Inspecting a decision

For debugging views, tools and teaching, the plugin reports what an evaluation did. These calls allocate; they are not
meant for every agent every frame.

| Call | Returns |
|---|---|
| `ULotfiSystem::GetInputVariables`, `GetOutputVariables` | `FLotfiVariable` per variable: name, range, and its terms, each with its membership function as a polyline (`CurveX`, `CurveY`): the exact breakpoints of piecewise-linear terms, 256 segments plus the characteristic points of smooth terms, none for Constant and Linear terms |
| `ULotfiSystem::Explain` (names), `ExplainIndexed` (C++, positions) | `FLotfiExplanation` of an evaluation, like `Evaluate` |
| `ULotfiBrainComponent::Explain` | The same for the component's current inputs; its outputs do not change |

`FLotfiExplanation` holds, per input, the value after the out-of-range policy and the degree of every term; per rule,
its text, antecedent degree, weight, activation and conclusions; per output, the value, whether it is the default, the
activation of every term (the rules that conclude it, combined with the output's aggregation) and the aggregated set
that was defuzzified (`SetX`, `SetY`; Mamdani outputs only). The demo's panel draws everything it shows from these
calls. They follow the C# `FuzzySystem.Explain`.

## C++ example: the NPC brain

The example uses the NPC brain of the Unity sample,
[`npc-brain.fll`](../unity/net.qorion.lotfi/Samples~/NpcBrain/Resources/npc-brain.fll) (13 rules); import it as
above. It maps the NPC's health, the distance to its opponent and the opponent's strength to how aggressive to be and
how fast to move.

| Variable | Range | Terms |
|---|---|---|
| input `health` (percent) | 0 to 100 | `critical`, `hurt`, `healthy` |
| input `distance` (metres) | 0 to 30 | `close`, `near`, `far` |
| input `threat` (percent) | 0 to 100 | `weak`, `even`, `strong` |
| output `aggression` | 0 (flee) to 100 (attack), 50 = circle cautiously | `flee`, `cautious`, `attack` |
| output `urgency` | 0 (stroll) to 1 (sprint) | `calm`, `alert`, `frantic` |

- Every term is a triangle or a trapezoid, and every input has `lock-range: true` (out-of-range inputs are clamped).
- Both outputs carry `# lotfi: integration Auto`, so the default From File integration computes the centroids exactly.
- When no rule fires, an output returns its `default:` (50 and 0.5).

| health | distance | threat | aggression | urgency |
|---|---|---|---|---|
| 90 | 20 | 30 | 85.3030 (attack) | 0.5000 |
| 50 | 5 | 85 | 15.5556 (flee) | 0.8444 |
| 85 | 25 | 85 | 50.0000 (cautious) | 0.4325 |

These are the C++ core's values; the conformance suite `lotfi-unity-npc-brain` checks them against the C# library at a
relative tolerance of 1e-12, and the automation tests check them in the engine (asset, component, this example, and
the packaged Shipping build). FuzzyLite ignores the directive and samples 100 midpoints (`defuzzifier: Centroid 100`);
Lotfi's compatible sampling, `midpoint(100)`, gives 85.3000 for the first aggression instead of 85.3030.

An NPC that evaluates the brain from C++ looks up the variable positions once, then evaluates without allocating. The
demo project compiles this example (`LotfiDemo/Source/LotfiDemo/NpcCharacter.*`) and a test runs it on the table above:

```cpp
// NpcCharacter.h
#pragma once

#include "CoreMinimal.h"
#include "GameFramework/Character.h"
#include "NpcCharacter.generated.h"

class ULotfiSystem;

UCLASS()
class ANpcCharacter : public ACharacter
{
	GENERATED_BODY()

public:
	/** The imported npc-brain.fll asset. */
	UPROPERTY(EditAnywhere, Category = "AI")
	TObjectPtr<ULotfiSystem> Brain;

	/** Aggression from 0 (flee) to 100 (attack) and urgency from 0 (stroll) to 1 (sprint); false when the brain is unusable. */
	bool Decide(double Health, double DistanceToOpponent, double Threat, double& OutAggression, double& OutUrgency);

private:
	int32 HealthIndex = INDEX_NONE;
	int32 DistanceIndex = INDEX_NONE;
	int32 ThreatIndex = INDEX_NONE;
	int32 AggressionIndex = INDEX_NONE;
	int32 UrgencyIndex = INDEX_NONE;
};
```

```cpp
// NpcCharacter.cpp
#include "NpcCharacter.h"

#include "LotfiSystem.h"

bool ANpcCharacter::Decide(double Health, double DistanceToOpponent, double Threat, double& OutAggression, double& OutUrgency)
{
	if (Brain == nullptr)
	{
		return false;
	}

	if (AggressionIndex == INDEX_NONE)
	{
		HealthIndex = Brain->FindInputIndex(TEXT("health"));
		DistanceIndex = Brain->FindInputIndex(TEXT("distance"));
		ThreatIndex = Brain->FindInputIndex(TEXT("threat"));
		AggressionIndex = Brain->FindOutputIndex(TEXT("aggression"));
		UrgencyIndex = Brain->FindOutputIndex(TEXT("urgency"));
		if (HealthIndex == INDEX_NONE || DistanceIndex == INDEX_NONE || ThreatIndex == INDEX_NONE || AggressionIndex == INDEX_NONE
			|| UrgencyIndex == INDEX_NONE)
		{
			UE_LOG(LogTemp, Error, TEXT("The NPC brain does not match: %s"), *Brain->GetLastError());
			AggressionIndex = INDEX_NONE;
			return false;
		}
	}

	double Inputs[3];
	Inputs[HealthIndex] = Health;
	Inputs[DistanceIndex] = DistanceToOpponent;
	Inputs[ThreatIndex] = Threat;
	double Outputs[2];
	if (!Brain->EvaluateIndexed(MakeArrayView(Inputs), MakeArrayView(Outputs)))
	{
		return false;
	}

	OutAggression = Outputs[AggressionIndex];
	OutUrgency = Outputs[UrgencyIndex];
	return true;
}
```

`EvaluateIndexed` is thread-safe; calls on one asset are serialised by a lock. To evaluate one model from many threads
in parallel, take the immutable engine and give each thread its own workspace. This calls the C++ core directly, so
the module needs `FPSemantics = FPSemanticsMode.Precise` ([Installation](#installation)):

```cpp
#include "LotfiCore.h" // the core (lotfi/lotfi.hpp) inside THIRD_PARTY_INCLUDES_START/END, with the precise-math check

TSharedPtr<const lotfi::fuzzy_system, ESPMode::ThreadSafe> Engine = Brain->GetEngine();
if (Engine.IsValid()) // null when the model does not compile
{
	lotfi::workspace Workspace = Engine->create_workspace(); // one per thread, reused for every evaluation
	double In[3] = {90.0, 20.0, 30.0}; // health, distance, threat: the order of the file
	double Out[2];                     // aggression 85.3030..., urgency 0.5
	Engine->evaluate(In, 3, Out, 2, Workspace); // allocation-free, no lock
}
```

The engine is shared, not owned by the asset: a copy taken with `GetEngine` keeps working after the asset is garbage
collected or its model changes.

## Behaviour

- **Numbers.** The core ports the C# reference: the same membership functions, operators, hedges, rule language,
  exact piecewise-linear pipeline, FuzzyLite-compatible midpoint sampling and `.fll` reader. It replays the
  pyfuzzylite golden suites at their tolerances (1e-9 for sampled integrals, 1e-12 for closed forms).
- **Floating point.** Results can differ in the last bits where the compiler contracts `a * b + c` into fused
  multiply-adds (common on ARM64); the tests build with `-ffp-contract=off`. In Unreal the `Lotfi` module builds with
  `FPSemanticsMode.Precise` (MSVC `/fp:precise`, Clang `-ffp-contract=off`). Fast math is not an option: with MSVC
  `/fp:fast` or Clang `-ffast-math`, NaN handling, the maxima defuzzifiers and number parsing break and hundreds of
  golden values fail.
- **Semantics** follow SPEC sections 2.4 to 2.6:
  - a NaN input makes every output NaN (checked before any input's out-of-range policy);
  - an output whose rules did not fire (or whose aggregated set has no area) returns its `default:` (NaN when the
    file has none);
  - `lock-range` on an output clamps the result, including the default;
  - the maxima defuzzifiers use the essential maximum, so a zero-width spike or a point value at a jump does not
    count;
  - degrees above 1 (heights above 1, `UnboundedSum` disjunction) are aggregated as FuzzyLite does, starting from the
    zero set;
  - the inference kind follows the defuzzifiers (integral: Mamdani; weighted: Takagi–Sugeno with Constant/Linear
    terms, Tsukamoto with monotonic terms).
- **Performance.** Evaluation with a workspace allocates nothing (verified by the core's tests with a counting
  allocator). In the engine, 1000 calls each of `ULotfiSystem::EvaluateIndexed`, of the engine with a workspace, and of
  the component's `SetInput`/`Evaluate`/`GetOutput` make no allocation after the first call (measured with the engine's
  game-thread allocation hook). The engine is immutable and shared freely between threads.

### `.fll` support

Matches the C# reader (`src/Lotfi/IO/FllReader.cs`):

- FuzzyLite 6 syntax and FuzzyLite 5 keys (`accumulation`, `lock-valid`, a T-norm in `activation`); keys, operator
  names and term types in any case.
- All 20 term types; the hedges `not`, `very`, `somewhat`, `extremely` and `seldom`; rule weights.
- Several rule blocks, merged when the operators their rules use agree; disabled blocks are skipped.
- The directives `# lotfi: integration Auto|Exact|Midpoint <n>` and `# lotfi: out-of-range Clamp|Allow|Throw`.
  `Throw` cannot raise an exception in Unreal: evaluation fails (returns false, every output NaN) when that input is
  out of range.
- Sampling resolutions (`defuzzifier: Centroid <n>`, `# lotfi: integration Midpoint <n>`) are integers from 2 to
  1 000 000. Parentheses nest at most 64 levels deep; `and`/`or` chains of any length are parsed and evaluated without
  recursion.
- Rejected with an error naming the line (they would change the model's meaning): disabled variables,
  `lock-previous: true`, activation methods other than General, `Function`, `Arc` and `SemiEllipse` terms, the hedge
  `any`, hedges in consequents, and the C#-only `Riemann`/`Trapezoid` integration directives.
- A range whose width times 64 overflows (about 1e306 and wider) is rejected at its variable, as by the C# variable
  builders: the grid and interpolation arithmetic would produce non-finite breakpoints.

## Tests

```powershell
pwsh unreal/run-tests.ps1                                  # everything below
pwsh unreal/run-tests.ps1 -EnginePath "D:\Epic\UE_5.8"     # another installation
pwsh unreal/run-tests.ps1 -Filter Lotfi.System -SkipPackage -SkipPluginBuild
```

The script builds the demo project, runs the automation tests headless (`UnrealEditor-Cmd ... -ExecCmds="Automation
RunTests Lotfi;Quit" -unattended -nullrhi`), compares the NPC simulation with the Unity sample's C# original (needs
`dotnet`), packages a Win64 Shipping build and runs its self-check, and runs `BuildPlugin -Rocket`. It prints a
summary and exits with 1 when a step fails. Logs, reports and the packaged build go to `-WorkDir` (default: a folder
in the temp directory).

| Tests | What they check |
|---|---|
| `Lotfi.System.*`, `Lotfi.Runtime.*`, `Lotfi.BrainComponent.*`, `Lotfi.Blueprint.*`, `Lotfi.Build.*` (plugin, `Source/Lotfi/Private/Tests`) | the NPC table and the tipper; integration modes; errors with line and column; name lookup and the case warning; the `EvaluateIndexed` contract; `CreateFromString`; `Explain` and the variable curves; the component's flow; parallel evaluation through the lock and lock-free; no allocation at steady state; garbage collection; the reflected Blueprint functions; precise floating point in the module |
| `Lotfi.Editor.*` (plugin, `Source/LotfiEditor/Private/Tests`) | importing a `.fll` file, reimporting it after a change, importing a broken file, the data asset factory, the Content Browser actions; the model editor (`Lotfi.Editor.ModelEditor.*`, see [The Lotfi Model Editor](#the-lotfi-model-editor)). |
| `LotfiDemo.*` (demo project) | the golden suites through `ULotfiSystem`; the self-check; the README's C++ examples; the simulation's determinism; that the demo's copies of repository files are unchanged |

The plugin's tests are self-contained (no repository paths) and compiled only with `WITH_DEV_AUTOMATION_TESTS`. In an
editor of your own project, run them in the Session Frontend (Automation tab, filter `Lotfi`).

Results with Unreal Engine 5.8.4 (Win64, MSVC 14.44):

- The plugin builds without warnings with `RunUAT BuildPlugin -Rocket` and in the demo project (Editor, Development
  and Shipping).
- 28 automation tests pass: 21 in the plugin (`Lotfi.*`) and 7 in the demo project (`LotfiDemo.*`).
- 81 golden suites (72 822 values) pass through `ULotfiSystem` in the Editor, suite by suite as in the standalone
  C++ tests.
- A packaged Shipping build replays 9 golden suites, the NPC table and 60 s of the NPC simulation; its numbers equal
  the Editor's bit for bit.
- `Lotfi` and `LotfiEditor` compile with `/fp:precise` in every target.

The repository holds no binary assets, so Blueprint graphs are not part of the automated tests. A test checks the
reflected functions and calls `Evaluate` through `ProcessEvent`, as a graph node does; the
[walkthrough](#blueprint-walkthrough) was followed by hand in the 5.8.4 Editor (15.555556 for health 50, distance 5,
threat 85).

### Manual checks of the Model Editor

Dragging, focus and shortcuts are not covered by the automation tests. Before a release, in the Editor:

- Double-click opens the editor; the tabs dock, resize and keep their layout; Add > Lotfi > Fuzzy Model creates,
  names and opens a model.
- The cursor changes over a handle; the handle follows the mouse, stops at its neighbours and snaps with Ctrl; the
  number fields follow; Ctrl+Z undoes a whole drag.
- Clicking a curve selects its term in the table; selecting a row thickens its curve.
- F2 and a slow double click rename variables and terms; an invalid or duplicate name is refused with the message.
- Delete removes the element clicked last and nothing else; typing in a field is not affected by Delete, F2 or Enter.
- Enter in the last rule adds an empty row; Shift+Enter breaks a long rule (joined into one line when committed).
- Dragging rows reorders the outline's variables and the rules.
- Ctrl+S applies and saves; with comments in the source, the first Apply lists them and asks; closing a modified tab
  asks; Export .fll... writes a file.
- The status menu lists the problems and a click selects the element.
- Sliders in Try It update the outputs, the plots and the rule list.
- The error page's buttons open the text and reload it after a fix.


## The C++ core

Works in any C++17 project:

```cpp
#include <lotfi/lotfi.hpp>

lotfi::fll_read_options options;
options.integration_override = lotfi::integration::automatic(); // exact results; omit to reproduce FuzzyLite
lotfi::result<lotfi::fuzzy_system> loaded = lotfi::read_fll(text, options);
if (!loaded)
{
    // loaded.error().line, .column, .message; to_string() gives "line 12, column 9: ..."
}

const lotfi::fuzzy_system& system = loaded.value(); // e.g. npc-brain.fll from the example above
lotfi::workspace scratch = system.create_workspace();
double in[3] = {90.0, 20.0, 30.0}; // health, distance, threat
double out[2];                     // aggression 85.3030..., urgency 0.5
system.evaluate(in, 3, out, 2, scratch);
```

For tools, `input_variable` and `output_variable` carry each term's `membership_function` (`term_functions`), and
`explain` reports per rule its degree and activation and per output whether the default was used (`defaults`).

Tools that edit models work on a `model_document` (`document.hpp`, `editing.hpp`; the Lotfi Model Editor is built on
them):

```cpp
lotfi::result<lotfi::model_document> read = lotfi::read_document(text); // the runtime's reader, not compiled
lotfi::model_document& model = read.value();
lotfi::rename_variable(model, /*input*/ true, 0, "hp");                 // rewrites the rules; "" or the refusal
lotfi::add_term(model, true, 0);                                         // a triangle in the widest gap
lotfi::document_check check = lotfi::check_document(model);             // every problem, at its field
std::string fll = lotfi::write_fll(model);                               // the C# writer's text, byte for byte
```

- The document holds what the runtime evaluates: variables with ranges, the out-of-range policy (`lock-range` and the
  Lotfi directive as one setting), the defuzzifier, default, aggregation and integration of every output; terms with
  their type and parameters; rules as text plus weight; the operators. The reader's defaults become explicit fields
  (for example the operators of the inference kind when the rule block omits them).
- `write_fll` ports the C# writer (`src/Lotfi/IO/FllWriter.cs`): FuzzyLite 6 layout, numbers in .NET's shortest
  round-trip format whatever the C locale, rules in canonical form, Lotfi directives for Auto and Exact integration
  and the Throw policy. For every `.fll` model of the conformance suite and the NPC brain it writes the same bytes as
  the C# library ([`conformance/models/written-by-lotfi-fll`](../conformance/models/written-by-lotfi-fll)).
- `read_document` keeps rules the reader cannot parse or resolve (they are reported, not dropped); anything else the
  reader rejects is an error with its line and column. `find_unsaved_content` lists what writing would drop from a
  hand-written text: free comments, `description:` lines, disabled rule blocks with rules.
- `check_document` reports problems of single elements (names, ranges, term parameters) with the reader's messages,
  then compiles the written text; a rule the compiler rejects is set aside and the rest compiled again, so every broken
  rule is found. Columns are counted in the rule's own text.
- Editing: add, remove, move and rename variables, terms and rules (renaming rewrites rules token by token: names that
  are prefixes of other names, hedged and negated uses; removing leaves the rules in place to be reported); Linear
  coefficients follow inputs that are added, removed or moved; `set_term_type` keeps a term where it was; `term_curve`,
  `term_handles` and `drag_handle` (the neighbours constrain a breakpoint, Ctrl snapping as `snap_to_range`) for plots;
  `new_model_document`; `save_state` and `load_state`, a lossless text form for undo buffers.

The headers refuse to compile under fast math (MSVC `/fp:fast`, GCC and Clang `-ffast-math` or
`-ffinite-math-only`) with an `#error` that names the fix; define `LOTFI_ALLOW_FAST_MATH` to accept results that
differ from the reference.

| Header | Contents |
|---|---|
| `core.hpp` | results, operators, hedges, locale-independent number parsing |
| `unicode.hpp`, `unicode_data.hpp` (generated) | identifier classification |
| `piecewise_linear.hpp` | exact set algebra |
| `membership.hpp` | term types |
| `rules.hpp` | rule language |
| `engine.hpp` | `fuzzy_system`, `workspace`, and the allocating diagnostics `explain` and `aggregated_set` |
| `fll.hpp` | `read_fll` |
| `document.hpp` | `model_document`, `read_document`, `write_fll`, `find_unsaved_content` |
| `editing.hpp` | `check_document`, the editing operations, plot handles, `new_model_document`, the state text |
| `lotfi.hpp` | umbrella header |

The standalone CMake project in [`cpp/`](../cpp) exposes the headers as the INTERFACE target `lotfi::lotfi` (through
`add_subdirectory(<repo>/cpp)` or, after `cmake --install`, `find_package(lotfi)`) and builds the tests:

```sh
cmake -S cpp -B build -DCMAKE_BUILD_TYPE=Release
cmake --build build
ctest --test-dir build --output-on-failure
```

The tests:

- replay every golden suite the runtime can run: the pyfuzzylite `fl-*` suites, the `lotfi-*` suites generated by
  the C# library (exact, automatic and weighted, relative tolerance 1e-12) and the scikit-fuzzy `skctrl-*` suites
  marked for comparison with exact mode. The replay (`cpp/tests/conformance_replay.hpp`) is shared with the Unreal
  demo project;
- assert every value at its suite's tolerance unless the reviewed deviation list `conformance/deviations.json`
  selects it. Its conditions are computed from this runtime's own evaluation, so both languages exclude the same
  values (today 12 values of `fl-sugeno-const-aggmax` and 3 of `skctrl-tipper-bisector`);
- cover the piecewise-linear algebra with the closed-form cases of the C# tests, the membership functions, the rule
  language and the `.fll` reader;
- compare the document writer with the C# writer byte for byte on the 49 `.fll` models of the conformance suite, the
  NPC brain and a synthetic model of awkward numbers (51 files), read each written text back and compare its
  evaluation with the original's bit for bit on a grid of inputs (beyond the range too), and write it a second time to
  the same bytes; check that every `.fll` model has a reference file; test the editing operations, renaming, the
  problems and their locations, the handles, the new model and the state text;
- port the C# regression tests (degrees above 1, maxima, denormal activations, the adaptive interpolant, rule chains
  of 100 000 propositions);
- check thread safety and allocation-free evaluation;
- compile the headers after defining the macros of Unreal Engine, Windows, X11 and POSIX (`check`, `verify`, `ensure`,
  `TEXT`, `PI`, `UE_PI`, `dynamic_cast`, `min`, `max`, `near`, `far`, `interface`, `IN`, `OUT`, `GetObject`,
  `CreateFile`, `UpdateResource`, `PF_MAX`, `TRUE`, `None`, ...).

CMake options: `LOTFI_CXX_STANDARD` (17 or 20), `LOTFI_SANITIZE` (ASan and UBSan), `LOTFI_NO_EXCEPTIONS` (on by
default, as in Unreal), `LOTFI_WARNINGS_AS_ERRORS` (on by default).

## License

MIT, like the rest of Lotfi.
