# Lotfi.DocGen

Renders the documentation figures into `docs/images/` as SVG. No third-party packages: a small SVG writer and plotting
layer plus the real Lotfi library, so every curve, breakpoint, degree, centroid, contour and error value is computed.

## Regenerate

From the repository root:

```powershell
dotnet run --project tools/Lotfi.DocGen
```

- `-- --out <directory>` writes elsewhere. The command also prints the error table behind the exact-vs-sampled figure.
- Output is deterministic (invariant culture, coordinates rounded to two decimals, fixed iteration order): two runs
  give byte-identical files.
- Re-run it when the sampling schemes in `src/Lotfi/Engine/Sampling` change; the error plot measures the library as it
  is.
- The generator fails rather than draw a claim that has stopped being true: if the tipper's default centroid is no
  longer bit-identical to `Integration.Exact`, if Riemann and Trapezoid stop coinciding on the tipper, or if the
  midpoint samples it draws no longer reproduce the library's `Midpoint(12)` centroid.

### Layout check

Text is measured with Arial's advance widths (Helvetica, Arial and Liberation Sans are metric-compatible) plus 3 %,
monospace at 0.61 em; every stroke and marker is recorded. After writing the files, the command lists any text that
overlaps another text, crosses a line or a marker, or comes within 4 px of the image edge, and exits with code 1. Fix
the layout until it exits with 0. Labels with several possible places (the degrees in the inference figure, the value
at the worked example in the contour plot) go to the nearest free spot by the same test.

## Style

The figures follow [`docs/design/BRAND.md`](../../docs/design/BRAND.md), which is binding: publication figures drawn at
display size (760 px wide, so 11 px text is 11 px on the page), transparent background, left and bottom spines,
outward ticks, no titles inside the image.

| File | Role |
| --- | --- |
| `Theme.cs` | The BRAND.md tokens of both themes and the two kinds of colour derived from them: series tints (18 % over the surface, opaque) and the sequential ramp (surface to series 1 in OKLab, sampled at the middle of each band); nothing else introduces a colour |
| `Svg.cs` | Deterministic SVG writer, text metrics and the layout check |
| `Plot.cs` | `Axes`: data-to-pixel mapping (linear or logarithmic), spines, ticks, titles, panel letters, lines, areas, markers, direct labels; point-list helpers |
| `Contours.cs` | Marching squares with oriented lines, and the filled regions above a level for the contour plot |
| `TipperModel.cs` | The quick-start tipper, the exactness check, and the term colours |
| `Figures/*.cs` | One class per figure; they only place things |

In the tipper figures colour follows the rule: an output term takes series 1, 2, 3 by position, and an input term the
colour of the consequent of the rule it appears in (`poor` and `rancid` are blue like `cheap`).

## Figures

Each figure exists as `<name>-light.svg` (for a white page) and `<name>-dark.svg` (for `#0D1117`). The images carry
only axes, units, panel letters and direct labels; the Markdown adds a one-sentence note under the picture:

```html
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/exact-vs-sampled-dark.svg">
  <img alt="…" src="docs/images/exact-vs-sampled-light.svg">
</picture>
```

| Name | Shows | Used in |
| --- | --- | --- |
| `exact-vs-sampled` | a: the tipper's aggregated output set for service 3, food 8 with its exact breakpoints, the 12 midpoint samples and both centroids; b: maximum centroid error of Midpoint, Riemann and Trapezoid against the number of samples (log–log) | README |
| `inference` | Mamdani inference for service 3, food 8: a, fuzzification with the degrees; b, the tip terms clipped at their activations; c, the aggregated set and its centroid | README, Concepts |
| `tipper-variables` | The three linguistic variables of the tipper, terms named directly | Getting started |
| `membership-gallery` | The 18 membership-function types on [0, 10], each with its builder call; open circles are the breakpoints of the six piecewise-linear (exactly integrable) types | Membership functions |
| `response-surface` | Filled contour plot of the tip over service and food, colour bar, the worked example marked | Concepts |

## Checking the output

Inside `<svg>` (with its `<title>` and `<desc>`), the files use only `<path>`, `<circle>` and `<text>`/`<tspan>`. To look at them, rasterise with
[resvg](https://github.com/RazrFalcon/resvg) (for example `@resvg/resvg-js`) at 760 px and 1520 px wide, light files on
`#ffffff` and dark files on `#0d1117`. A quick audit of BRAND.md's forbidden list must print nothing:

```powershell
Select-String -Path docs/images/*.svg -Pattern 'gradient|opacity|filter|rx=|<rect|<image|foreignObject|<script|<style'
```

The only colours in the files are the tokens of `Theme.cs` and the tints and ramp steps it derives; every `<text>` is
`ink` or `soft`.
