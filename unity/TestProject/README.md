# Lotfi test project

A Unity project (Unity 6000.3.29f1) that tests the `net.qorion.lotfi` package in a real Editor and in player builds. It
uses the package source through `"net.qorion.lotfi": "file:../../net.qorion.lotfi"` and runs its tests (`testables`).
`Library`, `Temp`, `Logs`, `UserSettings`, `Builds` and the imported sample are not committed.

| Path | Contents |
|---|---|
| `Assets/LotfiTestProject/Runtime` | Golden-file replay (plain C#, shared by the Editor tests and the players), the players' self-check, helpers |
| `Assets/LotfiTestProject/Editor` | Sample import and player builds; `Urp/` compiles only with the URP package |
| `Assets/LotfiTestProject/Tests` | Golden replay through Unity's Mono, the sample copy, the NPC Brain demo, the self-check in the Editor |

The commands below run in PowerShell from `unity/TestProject`; `$unity` is the Editor, for example
`C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe`. Outputs go to `Logs/` and `Builds/`.

## Setup

Once after cloning:

```powershell
pwsh ../build-package.ps1                                     # builds Lotfi.dll for netstandard2.1
Copy-Item ../dist/net.qorion.lotfi/Runtime/Plugins/Lotfi.dll, ../dist/net.qorion.lotfi/Runtime/Plugins/Lotfi.xml ../net.qorion.lotfi/Runtime/Plugins/
& $unity -batchmode -quit -projectPath . -logFile Logs/import.log -executeMethod Lotfi.TestProject.Editor.SampleSetup.ImportNpcBrain
```

The last command imports the NPC Brain sample as Package Manager › Samples › Import does, into
`Assets/Samples/Lotfi Fuzzy Logic/0.1.0/NPC Brain`. Run it again after changing the sample; a test fails when the copy
is out of date.

## Tests

```powershell
& $unity -batchmode -projectPath . -logFile Logs/editmode.log -runTests -testPlatform EditMode -testResults Logs/editmode.xml
& $unity -batchmode -projectPath . -logFile Logs/playmode.log -runTests -testPlatform PlayMode -testResults Logs/playmode.xml -lotfiSelfCheck Logs/selfcheck-editor.txt
```

- EditMode: the package's importer, inspector and Model Editor tests, every golden suite of `conformance/` except those
  with entries in `deviations.json` and informational ones (161 of 182: FuzzyLite, scikit-fuzzy, Octave, MATLAB and
  Lotfi's own), replayed through `Lotfi.dll` as Unity's Mono runs it, and the Model Editor's round trip of every `.fll`
  and `.fis` model in `conformance/models` (saved unchanged, the library's text; bit-identical results on a grid).
- PlayMode: the package's runtime tests, the demo scene for 30 simulated seconds (nothing logged, every behaviour
  shown, every decision equal to the core's), and the players' self-check in the Editor, which writes the result file.
- Run without `-nographics`: the inspector and demo tests draw.

## Players

```powershell
& $unity -batchmode -quit -projectPath . -logFile Logs/build-mono.log -executeMethod Lotfi.TestProject.Editor.PlayerBuilds.BuildMono -lotfiBuildOut Builds/Mono
& $unity -batchmode -quit -projectPath . -logFile Logs/build-il2cpp.log -executeMethod Lotfi.TestProject.Editor.PlayerBuilds.BuildIl2Cpp -lotfiBuildOut Builds/IL2CPP
Builds/Mono/LotfiTestProject.exe -batchmode -nographics -logFile Logs/mono.log -lotfiSelfCheck Logs/selfcheck-mono.txt
Builds/IL2CPP/LotfiTestProject.exe -batchmode -nographics -logFile Logs/il2cpp.log -lotfiSelfCheck Logs/selfcheck-il2cpp.txt
pwsh ../tools/Compare-SelfCheck.ps1 Logs/selfcheck-editor.txt Logs/selfcheck-mono.txt Logs/selfcheck-il2cpp.txt
```

- Windows x64 players of the demo scene; the IL2CPP build strips managed code at level High. The golden files are
  copied into the players' StreamingAssets after the build; the project's player settings are restored.
- `-lotfiSelfCheck <file>` replays the golden suites, replays `lotfi-unity-npc-brain` again through the brain imported
  into the sample's Resources folder, records 30 simulated seconds of the demo, writes the file and exits with 0 or 1.
- `Compare-SelfCheck.ps1` compares every value bit for bit; NaNs count as equal whatever their sign bit (Mono and
  IL2CPP differ there).

## Model Editor

### Manual checklist

What the tests cannot judge; click through it in an interactive Editor after changing the window:

1. Double-click `npc-brain.fll` (or another `.fll`): the window opens on it; *Open in Lotfi Editor* in the inspector
   does the same; a `.fis` file opens read-only.
2. Select `aggression`, click the `cautious` curve: it gets thicker and shows handles. Drag a handle: the field follows
   live, the term never turns invalid, Ctrl snaps to 1/100 of the range, one Undo undoes the whole drag.
3. Hover a handle: the cursor changes. Click empty plot space: nothing changes.
4. *Add Term*: a triangle appears in the widest gap and its name is selected for typing; type a name and press Enter.
5. In the outline: F2 and a slow double click rename; Escape cancels; drag a variable within its list; the context menu
   adds inputs and outputs. Renaming a variable changes the rules that use it.
6. Rules: type a rule with a typo; after a short pause the parser's message appears under it with the caret under the
   typo, *Save* is disabled and the status menu lists the problem and jumps to it. Enter in the last row adds a row;
   drag a row by its grip.
7. Delete removes the selected term or rule while no text field has the focus; inside a text field it deletes text.
8. Ctrl+S saves (also while typing in a field); the tab's unsaved marker disappears; the inspector shows the saved
   model; closing the window with changes asks to save.
9. Undo and Redo (Ctrl+Z, Ctrl+Y) after edits, renames and a revert.
10. Switch the editor theme (Preferences › General): the window and its plots follow after reopening it.
11. Edit the open file in a text editor and save it: the window reloads it (or reports the change if it has unsaved
    changes).

## URP

In a copy of the project at a short path (Unity hits the 260-character path limit in deep package folders), add
`"com.unity.render-pipelines.universal": "17.3.0"` to `Packages/manifest.json`, point `net.qorion.lotfi` at the
package with an absolute `file:` path, run `-executeMethod Lotfi.TestProject.Editor.UrpSetup.UseUrp -quit` (it also
switches the copy to linear colour space, as URP projects are; the committed project is gamma), then the demo test.
