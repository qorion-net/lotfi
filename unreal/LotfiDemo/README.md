# LotfiDemo

The Unreal Engine demo and test project of the Lotfi plugin. It holds no binary assets: the scene is built in C++ on the
engine's empty map (`/Engine/Maps/Entry`), and the NPC brain is loaded at run time from the text file
`Data/npc-brain.fll`.

- **The NPC demo.** An NPC with a fuzzy brain attacks, circles or flees an opponent. Each decision is made by the
  plugin's Lotfi Brain component. A panel shows what the library computes for it: the three inputs with their terms and
  degrees, the aggregated `aggression` set with its exact centroid, the rules that fired, and `urgency`.
- **The tests that need the repository.** The golden conformance suites replayed through the plugin, a self-check that
  a packaged build runs too, and checks that the files copied from the repository are unchanged.

## Requirements

- Unreal Engine 5.8 (tested with the launcher build 5.8.4 on Win64) and Visual Studio 2022 with the C++ workload.
- The repository around the project. The plugin is used in place: `"AdditionalPluginDirectories": ["../"]` in
  `LotfiDemo.uproject` makes the engine find `unreal/Lotfi`. The golden-suite replay includes
  `cpp/tests/conformance_replay.hpp`.

`EngineAssociation` is `5.8`. For another installed version, right-click `LotfiDemo.uproject` > Switch Unreal Engine
version, or edit `EngineAssociation` (for example `5.7`). The target files use `BuildSettingsVersion.Latest`, so they
need no change. Only 5.8.4 was built.

## Run

```powershell
pwsh unreal/run-tests.ps1                     # build, all tests, packaged Shipping self-check, BuildPlugin -Rocket
pwsh unreal/LotfiDemo/capture.ps1             # record the demo: frames, MP4, GIF, stills
```

To watch the demo, run the project as a game (or open it in the Editor and press Play):

```powershell
& "C:\Program Files\Epic Games\UE_5.8\Engine\Binaries\Win64\UnrealEditor.exe" unreal\LotfiDemo\LotfiDemo.uproject -game -windowed -ResX=1280 -ResY=720
```

Command-line switches of the game:

| Switch | Effect |
|---|---|
| `-LotfiSeed=<n>` | Seed of the simulation (default 3). |
| `-LotfiCapture=<folder>` | Capture mode: renders at 2560 x 1440, writes `frame_0000.png`, ... at 1280 x 720 and `frames.csv`, then quits. Simulated time advances exactly 1/30 s per frame. |
| `-LotfiCaptureStart=<s>`, `-LotfiCaptureSeconds=<s>` | Skip that much simulated time first; length of the capture (default 14 s). |
| `-LotfiSelfCheck=<file>` | Self-check: runs before any window or map, writes the result file and exits with 0 (passed) or 1. |

## Capture

`capture.ps1` runs the Editor binary with `-game -RenderOffscreen` (no window), then ffmpeg (on `PATH`):

| Output | |
|---|---|
| `frames\frame_*.png`, `frames\frames.csv` | 1280 x 720 frames; per frame the simulated time, aggression, urgency and behaviour |
| `demo.mp4` | H.264, 1280 x 720, 30 fps |
| `demo.gif` | 760 px wide, 15 fps, one palette for the clip (`palettegen`, `paletteuse`) |
| `stills\` | the first and last frame, and the middle of the longest stretch of each behaviour |

The default clip, seed 3 from 1.5 s to 15.5 s, shows attack, circle and flee. Every look parameter (colours, light,
exposure, camera, panel layout, font sizes) is in `Source/LotfiDemo/DemoLook.h`.

## Layout

| Path | Contents |
|---|---|
| `Source/LotfiDemo/` | The game: scene, agents, panel (`DemoHud`), viewport layout, capture. It uses the plugin only through `ULotfiSystem` and `ULotfiBrainComponent` and keeps the default floating-point semantics. |
| `Source/LotfiDemoSimulation/` | Deterministic code, compiled with `FPSemantics = Precise`: the NPC simulation, the golden-suite replay through `ULotfiSystem` (`DemoConformance`), the self-check, and the tests `LotfiDemo.*`. |
| `Data/npc-brain.fll` | Copy of `unity/net.qorion.lotfi/Samples~/NpcBrain/Resources/npc-brain.fll`. |
| `Data/SelfCheck/` | Copies of 9 golden suites from `conformance/golden` and their models, for the packaged self-check. |
| `Tools/SimulationParity/` | Runs the Unity sample's C# simulation with the .NET library, for comparison with the C++ port. |
| `capture.ps1` | Recording. |

`Data/` is staged into the `.pak` as non-asset files (`RuntimeDependencies` in `LotfiDemoSimulation.Build.cs`). The
tests `LotfiDemo.Files.*` fail when a copy differs from its original in the repository.

## The NPC simulation

`Source/LotfiDemoSimulation/Public/NpcSimulation.h` is a line-by-line port of the Unity sample's
`Simulation/*.cs`: the same rules, tuning, SplitMix64 seeding and order of random draws. Only the presentation events
(`SimulationEvents`) are left out. `run-tests.ps1` runs both with seed 3 for 3600 steps (60 s): the C++ port with the
plugin's component and the C# original with the .NET library give the same positions, health, threat, aggression and
urgency, bit for bit, at every sampled step on the tested machine.

What differs from the Unity sample is the presentation, in the repository's figure style:

- matte agents in fixed colours (NPC blue, opponent vermilion), each with a cone pointing where it faces and a 3 s
  trail on the ground;
- labels in ink: "NPC · attack 85.3" (behaviour and aggression: below 35 flee, above 65 attack, circle in between) and
  "opponent". When the two would overlap each other or an agent, the lower agent's label moves below its feet, and
  failing that both go on two lines above the agents. Every label in the scene sits on a backdrop in the ground's
  colour, so a trail or ring passing under it stops short of it;
- flat rings around the opponent where the `distance` terms hand over (computed from the terms' curves), with the zone
  names between them, clear of the agents, their labels and the trails; a name that does not fit whole in the view
  (with a 24 px margin) is left out;
- a fixed camera framed for the agents: over the default clip the box around both agents and their labels is centred
  in the 3-D view, an agent is about 44 px wide at 1280 x 720, the inner ring stays in view and the outer ring is
  cropped;
- the panel on the right, drawn only from `GetInputVariables`, `GetOutputVariables` and `Explain`.

## Packaging

UAT stages every file below one of a project's `AdditionalPluginDirectories` under `RemappedPlugins/`
(`DeploymentContext.cs`, UE 5.8). This project lies inside its own plugin directory (`unreal/`), so a package made in
place is broken. `run-tests.ps1` therefore packages a copy of the project in which the plugin sits in `Plugins/Lotfi`,
the installation `unreal/README.md` describes.
