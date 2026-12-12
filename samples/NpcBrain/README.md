# NPC brain, headless

The [Unity NPC Brain sample](../../unity/net.qorion.lotfi/Samples~/NpcBrain/README.md) as a .NET console program: an
NPC whose fuzzy brain decides between attacking, circling cautiously and fleeing an opponent, and a report of what it
decided and why.

- Same code and model, not a copy: `NpcBrain.csproj` links the Unity sample's engine-free `Simulation/*.cs` and its
  `Resources/npc-brain.fll`.
- Every step (1/60 s) the brain receives `health`, `distance` and `threat` and returns `aggression` (0 = flee,
  50 = cautious, 100 = attack) and `urgency` (0–1); the NPC steers by them.
- The default seed, 3, is the Unity demo's, so the console replays the fight you see after pressing Play.

```sh
dotnet run --project samples/NpcBrain                      # timeline of the first 60 s
dotnet run --project samples/NpcBrain -- --explain 9.8     # why the NPC decided what it did at t = 9.8 s
dotnet run --project samples/NpcBrain -- --seed 7 --seconds 120
dotnet run --project samples/NpcBrain -- --csv run.csv           # every step as CSV
dotnet run --project samples/NpcBrain -- --help
```

The timeline lists every change of phase with that step's inputs and outputs and the aggression terms behind the
decision, interleaved with events (chases, blows, rests), then strip charts and a summary:

```text
    8.0 s  CAUTIOUS  health  45.1 · distance  1.8 m · threat  11.1  →  aggression 62.8 · urgency 0.59
                     attack 0.60 ← #3 hurt · threat weak;  flee 0.25 ← #6 critical
   12.3 s  · the opponent gives up the chase and rests
   12.3 s  FLEE      health  48.6 · distance  3.1 m · threat  63.7  →  aggression 32.8 · urgency 0.64
                     flee 0.43 ← #5 hurt · threat strong;  cautious 0.32 ← #4 hurt · threat even
```

- `--explain <t>` prints Lotfi's full `Explain` report for one step: every term degree, every rule activation, the
  aggregated `aggression` set with its breakpoints and its exactly computed centroid.
- `--csv <file>` writes every step.
- Output is deterministic and culture-invariant: a seed always replays the same run.

## One brain everywhere

| Where | How |
|---|---|
| .NET | This program, or `FuzzySystem.Load("npc-brain.fll")` in your own code |
| Unity | The [NPC Brain sample](../../unity/net.qorion.lotfi/Samples~/NpcBrain/README.md) runs this simulation with this file, rendered in 3D with a live overlay |
| Unreal | The plugin imports `.fll` files as Lotfi Fuzzy System assets; its [Blueprint walkthrough](../../unreal/README.md#blueprint-walkthrough) uses this brain's variables (`health`, `distance`, `threat` → `aggression`), so `npc-brain.fll` plugs in as it is. Shared golden conformance suites hold its C++ runtime to the C# library's numbers |

## Files

| File | Contents |
|---|---|
| `Program.cs` | Command line. |
| `Recording.cs` | Runs the linked simulation and records every step through an observing `INpcDecisionMaker`, so the recording holds the exact inputs the brain received and the outputs it returned; replays any step with `Explain`. |
| `Timeline.cs` | The console reports. |
| `Simulation/*.cs`, `npc-brain.fll` | Linked from `unity/net.qorion.lotfi/Samples~/NpcBrain` (not in this folder). |
