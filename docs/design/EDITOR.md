# Lotfi Model Editor — design

A window inside Unity and Unreal Engine for creating and editing a fuzzy model without writing text, while watching
what the model computes. The two implementations follow this document; where an engine forces a difference, the
difference is noted in that engine's README.

## Principles

1. **The `.fll` text is the model.** The editor reads it into a document, edits the document, and writes `.fll` text
   back with the library's writer. There is no editor-only state: what the editor saves, a text editor can open, and
   the reverse. Both engines write the same text for the same model.
2. **Native tool, not a branded panel.** Standard controls, fonts, spacing and theme of the host editor (Unity: UI
   Toolkit editor styles, light and dark; Unreal: Slate core styles). Lotfi's palette appears only inside plots, as
   the series colours of [BRAND.md](BRAND.md) for the current theme. No logo, no custom chrome, no decoration.
3. **Every edit is checked by the runtime's own parser and compiler**, immediately. A problem is shown at the field
   that caused it, in the library's words (the same message a user gets from code). The model on the right keeps
   showing the last valid state.
4. **Nothing is lost silently.** Unsaved changes are marked and guarded on close; undo and redo use the host editor's
   undo system; anything the writer cannot keep (free comments in a hand-written file) is announced before the first
   save.

## Layout

One window, three columns, resizable splitters; the same arrangement in both engines.

```
┌ Toolbar: model name · Save · Revert · status (valid / n problems) ────────────────────────────────┐
├ Outline ────────┬ Detail ───────────────────────────────────────────┬ Try it ─────────────────────┤
│ Inputs          │ (for a variable)                                  │ one slider per input, with  │
│   health        │ name · range min, max · per-kind settings         │ a number field              │
│   distance      │ ┌ plot: all terms of the variable ──────────────┐ │                             │
│   threat        │ │ selected term thicker, with drag handles      │ │ per output: value, and the  │
│ Outputs         │ └───────────────────────────────────────────────┘ │ aggregated set with its     │
│   aggression    │ terms table: ■ name · type · parameters · remove  │ centroid line (Mamdani)     │
│   urgency       │ + Add term                                        │                             │
│ Rules (13)      │ (for Rules) one row per rule: text · weight ·     │ firing rules, strongest     │
│ Settings        │ activation bar · remove; + Add rule               │ first, with activation bars │
└─────────────────┴───────────────────────────────────────────────────┴─────────────────────────────┘
```

- **Outline.** Inputs, outputs, Rules, Settings. Add and remove variables here (buttons and context menu); rename
  with F2 or a slow double click; drag to reorder within inputs or outputs.
- **Detail** shows the selected outline item.
  - *Variable*: name, range; inputs: out-of-range policy; outputs: defuzzifier, default value, lock range. The plot
    spans the column: left and bottom axes with range ticks, y from 0 to 1 (or the tallest term), every term in its
    series colour, the selected one thicker. The table under it lists the terms: colour marker, name, type (every
    type the engine's `.fll` reader accepts), the type's named parameters as number fields, remove.
  - *Rules*: one row per rule, in order: the rule text in a monospace field, weight, an activation bar for the
    current Try-it inputs, remove. Rows reorder by dragging. Rule text is the library's rule language; a row with an
    error shows the parser's message under it and marks the position.
  - *Settings*: model name; conjunction, disjunction, implication and aggregation operators; integration.
- **Try it.** Sliders (and number fields) for the inputs; for each output its value, and for Mamdani outputs the
  aggregated set with the term outlines and a line at the result, in the style of the `inference` figure; then the
  rules that fire, strongest first. It evaluates the working copy after every valid edit.

## Interaction

- **Plot handles.** Piecewise-linear terms (triangle, trapezoid, ramp, rectangle) have one handle per breakpoint;
  Gaussian and bell terms have a centre handle and a width handle. Dragging moves the parameter horizontally and
  updates the number fields live; neighbours constrain it so the term stays valid (a ≤ b ≤ c). Holding Ctrl snaps to
  1/100 of the range. Clicking a curve selects its term. Other types are edited through their fields only.
- **Add term** puts a triangle in the widest gap between existing terms and selects its name for typing. **Add
  variable** and **Add rule** behave likewise (a rule starts as an empty row with the cursor in it).
- **Renaming** a variable or a term rewrites the rules that use it. **Removing** one that rules still use leaves
  those rules in place, marked with the parser's "unknown term/variable" message; nothing is deleted by cascade.
- **Keyboard.** Ctrl+S save; host undo/redo; Delete removes the selected term, rule or variable (with undo); F2
  rename; Enter in the last rule row adds a row.
- **Validation** runs after every change (debounced); the toolbar status lists the problems and clicking one selects
  its field.
- **Save** writes the text with the library's `.fll` writer and makes the engine pick it up (Unity: writes the file
  and reimports it; Unreal: updates the asset's `Source`, with *Export .fll…* for a file). Save is unavailable while
  the model has problems; Revert reloads from disk or asset.
- **Opening.** Double-clicking a model asset opens the editor; its inspector or details panel has an *Open in Lotfi
  Editor* button. **Creating**: the engine's asset-creation menu gains *Lotfi › Fuzzy Model*, which makes a minimal
  valid model (one input, one output, two terms each, one rule) and opens it.
- A file that does not parse opens as an error page: the message with its line and column, and a button to open the
  text externally.

## Decisions made while building

- **Add term** adds a triangle only where a triangle is valid: a Takagi–Sugeno output gets a Constant, a Tsukamoto
  output a ramp.
- **More than three terms.** The three series colours repeat; dashed and dotted lines and the term names tell the
  terms apart.
- **Unity** saves the file (Save); **Unreal** follows its own editors: *Apply* writes the asset's `Source`, and the
  standard Save applies first and then saves the asset.
- **Validation** lists every independent problem at once, not only the first.

Remaining differences between the engines are listed in each engine's README.

## Out of scope for the first version

Response-surface view, rule auto-completion, a graph or node view of the rules, editing `.fis` files in place (Unity
opens them read-only with *Save as .fll*), Sugeno and Tsukamoto conveniences beyond the terms table, localisation.

## Verification

- The document layer (edit operations, renaming, validation, undo) is plain code with unit tests, no UI needed.
- Writing is checked by round trips over every `.fll` model in `conformance/models`: read → write → read gives a
  system that evaluates bit-identically, and a second write is byte-identical to the first. The C++ writer's text
  equals the C# writer's, byte for byte, on reference files generated by the C# library.
- The window is exercised by UI tests where the engine has a UI test framework (open, add a term, drag a handle,
  type a broken rule, save), and captured to images in both themes for review. What only a person can judge (feel of
  dragging, focus, shortcuts) is listed as a manual checklist.
