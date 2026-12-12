# NPC Brain sample

An NPC with a fuzzy brain smoothly decides between attacking, circling cautiously and fleeing an opponent. A panel on the
right shows what the brain computes, live: the three inputs on their membership functions, the aggregated `aggression`
set with its exactly computed centroid, the rules that fire, and `urgency`.

## Run it

Either way works, with no setup and no input:

- open `NpcBrainDemo.unity` and press **Play**, or
- choose **Tools › Lotfi › Create NPC Brain Demo Scene** and press **Play**.

The demo builds its scene at run time from primitives (ground, NPC, opponent, camera and light), so it needs no
assets. It is made for the Built-in pipeline and URP (checked in the Editor with both, in gamma and in linear colour
space). It uses the built-in modules Physics, Audio and IMGUI. Notes:

- **Materials.** In the Editor it copies the render pipeline's default material and makes it matte. Player builds do not
  always contain that material (URP's default material exists only in the Editor); the demo then uses the pipeline's Lit
  shader if the build contains it. To be safe in builds, assign a material to the demo component.
- **Light.** The demo sets a flat ambient light and turns off environment reflections while it runs (and restores both
  when it ends), balanced so that the floor shows its colour exactly in gamma and in linear projects.
- **HDRP** is not supported: it ignores the camera background and the ambient settings and uses physical light units.
- **Empty scene.** A Main Camera already in the scene is borrowed and restored when the demo ends; the demo always adds
  its own light. The arena is built at the world origin.
- **Resources.** The brain lives in a Resources folder so that the scene needs no asset reference; this also puts the
  few-kilobyte model into every player build of the project. Move it out and assign it to the demo if you prefer.

While it runs, select **NPC** in the Hierarchy: the `FuzzyBrain` inspector shows the brain's inputs, rule activations
and outputs live.

### Keys

With the legacy Input Manager enabled (**Edit › Project Settings › Player › Active Input Handling**: *Input Manager
(Old)* or *Both*):

| Key | Action |
|---|---|
| **Space** | Pause and resume (the panel keeps the last decision) |
| **R** | Restart with the next seed |
| **H** | Hide or show the panel and the labels in the scene |
| **1** / **2** / **3** | Half, normal and double speed |

## What you see

The look follows the repository's figures: a light studio, the NPC always in blue, the opponent always in vermilion,
everything else grey, text in ink. Colours never change with the state; the labels and the panel carry it.

- **The NPC** (blue capsule) and **the opponent** (vermilion capsule) each have a nose that shows where they face and a
  thin line of their last 3 seconds of movement. The label above the NPC gives its behaviour and its aggression
  (`NPC · attack 83.4`: below 35 flee, above 65 attack, circle in between); the opponent is labelled `opponent`. The
  labels move aside when the two come close, so they never overlap.
- **The rings** around the opponent are where the brain's `distance` terms hand over: where *close* falls below *near*
  and *near* below *far* (4.67 m and 12.29 m for `npc-brain.fll`). They are read from the model, so they move if you
  edit it; the zones are named on the ground.
- **The panel**, top to bottom:
  - each input (`health`, `distance`, `threat`) as a plot of its terms with the current value marked by a vertical line
    and a dot on every term it reaches; the value is at the top right, every term's degree in the legend;
  - `aggression`: the three terms, the aggregated set (grey with an ink outline) and a vertical line at its exact
    centroid with the value;
  - the rules behind `aggression` that fire (activation above 0.01), strongest first, at most three: the rule, a bar of
    its activation in the colour of the term it concludes, and the activation;
  - `urgency`.
- **The opponent's behaviour**: it patrols, chases the NPC when it comes close, hits it at close range, and gives up when
  the NPC escapes or it lands no hit for a while. Its strength (`threat`) drifts over time and drops while the NPC lands
  blows.
- **The loop**: the healthy NPC engages, gets hurt, hesitates and circles, retreats when outmatched, regenerates when
  safe, and re-engages, all from 13 rules.

The panel is drawn with IMGUI over a CPU-rasterised, anti-aliased texture, so it looks the same in every pipeline. Its
sizes are pixels of a 1280 × 720 frame scaled to the screen height (no text under 18 px, no line under 2 px at
1280 × 720); every colour and size is in `Presentation/NpcBrainPalette.cs`.

With seed 3 (the scene's default), simulated seconds 1.5 to 15.5 show all three behaviours: attack,
circle, flee.

## Files

| Path | Contents |
|---|---|
| `Resources/npc-brain.fll` | The brain (FuzzyLite Language). Inputs `health` 0–100, `distance` 0–30 m, `threat` 0–100; outputs `aggression` 0–100 and `urgency` 0–1. Piecewise-linear terms and `# lotfi: integration Auto` make every centroid exact. |
| `Simulation/` | The arena simulation in plain C# without Unity types (assembly `Lotfi.Samples.NpcBrain.Simulation`, *No Engine References*): deterministic for a seed and fixed time step. |
| `Presentation/` | The Unity side: `NpcBrainDemo` (bootstrap), `ArenaView` (scene), `NpcBrainHud` and `HudPlot` (panel and labels), `NpcBrainPalette` (every colour and size) and a `FuzzyBrain`-backed decision maker. |
| `Editor/` | The **Tools › Lotfi › Create NPC Brain Demo Scene** menu item. |
| `NpcBrainDemo.unity` | A scene with one GameObject that has `NpcBrainDemo`. |

## How the brain drives the NPC

Each simulation step (1/60 s) the brain receives `health`, `distance` and `threat` and answers with `aggression` and
`urgency`. The NPC blends three steering directions by aggression (away from the opponent
at 0, circling it at a safe distance at 50, towards it at 100) and scales its speed by urgency, so its behaviour changes exactly as smoothly as the
brain's outputs. Edit `npc-brain.fll` (or assign another brain to the demo) and press Play again to see the difference.
