# Lotfi visual style — publication figures

Lotfi is a numerical library; its visuals should look like they came out of a paper, not a product page. One sentence
decides every question: **would this pass as a figure in a journal article?** If an element would not appear in a
journal figure, it does not appear here.

## Principles

1. **One message per figure.** A figure answers one question. If it needs a headline, a slogan or a paragraph inside
   the image, it is two figures or a table.
2. **Notes live in the text, and they are short.** The image carries axes, units, panel letters and direct labels.
   Anything else is one plain sentence in Markdown under the figure, referring to the panels by letter. No numbered
   captions, no paragraphs.
3. **A figure must earn its place.** It is shown once, at the point where the reader needs it, and only if it shows
   what the library does. If it repeats another figure or decorates a page, it goes.
4. **Data ink only.** No decoration: no banners, crop marks, badges, display numerals, drop shadows, gradients,
   glows, rounded cards or background panels. No title inside the image.
5. **Quiet colour.** Black/grey for structure; at most three categorical colours, used only to tell series apart, and
   always backed by a second cue (marker shape, line style or a direct label).
6. **Readable at README width.** Figures are drawn at their display size (760 px wide), so 11 px text is 11 px text.

## Tokens

| Token | Light theme | Dark theme | Use |
|---|---|---|---|
| background | transparent (drawn for `#FFFFFF`) | transparent (drawn for `#0D1117`) | Figures have no background rectangle |
| `ink` | `#1A1A1A` | `#D8DCE1` | Axes, ticks, data outlines, primary text |
| `soft` | `#5F6368` | `#8B949E` | Tick labels, secondary text |
| `grid` | `#E3E5E8` | `#262C34` | Horizontal reference lines (only where read-off matters) |
| `fill` | `#E9EBEE` | `#222830` | Neutral area fill under a single set |
| series 1 | `#0072B2` | `#4A9EDB` | Blue |
| series 2 | `#D55E00` | `#E66F3D` | Vermilion |
| series 3 | `#009E73` | `#1FAE8C` | Green |

The light series colours are the Okabe–Ito colour-blind-safe set; both rows pass the dataviz palette validator
(lightness band, chroma, CVD separation, contrast) against their surface. Series colours are assigned in this fixed
order and never cycled; a fourth series means small multiples, not a fourth colour. Tinted area fills for a series are
opaque mixes of the series colour with the surface (18 % colour), never `opacity`.

Sequential data (the response surface) uses a single-hue ramp from the surface colour to series 1, in at most seven
discrete steps, with a labelled colour bar.

## Type

`Helvetica, Arial, 'Liberation Sans', sans-serif`: the sans-serif of journal figures; the three faces are
metric-compatible, so layouts hold on every platform.

- Tick labels 11 px `soft`; axis titles 12 px `ink`, sentence case, with units in parentheses: `tip (%)`.
- Direct labels and legends 10.5–11 px `ink`. **Text is never drawn in a series colour**; a small marker in the
  series colour sits next to the label instead.
- Panel letters **a**, **b**, **c**: 14 px bold `ink`, top left of each panel, outside the plot area.
- Code (builder calls) in `ui-monospace, 'Cascadia Mono', Menlo, Consolas, monospace`, 10 px `soft`.
- Powers of ten as real superscripts (10⁻³), minus as U+2212.

## Marks

- Axes: left and bottom spines only, 1 px `ink`; ticks 4 px outward; no box, no top/right spines.
- Data lines 1.5 px, round joins. Reference/helper lines 1 px. Dashes `4 3` for the second cue.
- Markers 2.6 px radius: filled circle, filled square, open triangle (series 1, 2, 3); open circle in `ink` for exact
  breakpoints.
- Areas under a fuzzy set: flat `fill` (or the series tint) with a 1.5 px outline.
- A crisp result (a centroid) is a 1.25 px vertical `ink` line with a short direct label (`exact 18.006`); compared
  values use a dashed line in the series colour of the method they belong to.
- Leave generous margins; nothing touches the image edge. Labels never overlap marks or each other.

## Logo

- **Wordmark**: "Lotfi" in STIX Two Text Semibold (the typeface family of scientific publishing; OFL), converted to
  outlines, next to the mark. Source: `assets/src/build-brand.mjs`.
- **Mark**: the textbook picture of a three-term fuzzy partition (low shoulder, medium triangle, high shoulder) drawn
  in line, with one crisp value marked on its axis in series 1.
- No effects, no recolouring, no enclosing shapes.

## Engine demos (Unity and Unreal footage)

The NPC demo is a moving figure, not a game. The same rules apply, plus:

- **Scene.** A bright, neutral studio: matte light-grey ground, soft even light with soft shadows, plain light
  background with no visible horizon. No bloom, lens flares, vignette, chromatic aberration, film grain, motion blur,
  depth of field or auto-exposure; no particles or glowing trails.
- **Actors.** Clean primitives. The NPC is series 1 (blue), the opponent series 2 (vermilion); they keep their colour.
  Everything else is grey. State is never shown by colour alone: a short label above the NPC names its behaviour and
  the aggression value. Ground markings only where they carry meaning (the distance terms' boundaries).
- **Panel.** One opaque white panel on the right, about 40 % of the frame; square corners, no shadow, no transparency.
  It shows what the library computes, live, in the language of the `inference` figure: each input as a membership
  plot with a marker at the current value and its degrees; `aggression` as the aggregated set with a line at the exact
  centroid and its value; `urgency`; and only the rules that are firing, with activation bars. No title, no slogan,
  no display-size state word, no key hints. Text is `ink`/`soft`, never a series colour, and never overlapped by a
  marker.
- **Camera.** Fixed three-quarter view of the arena on the left; no shake, no cuts.
- **Legibility.** Captured at 1280×720 and shown about 760 px wide: no text under 18 px, no line under 2 px in the
  capture.
- **Footage.** Deterministic (fixed seed and time step), 12–15 s, covering attack → circle → flee.
