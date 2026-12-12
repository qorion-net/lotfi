// Builds the Lotfi brand assets. The SVGs need nothing but Node:
//
//   node assets/src/build-brand.mjs
//
// PNGs (icon.png, social-preview.png) are rendered when @resvg/resvg-js can be resolved, e.g.
//
//   npm install --prefix <some-scratch-dir> @resvg/resvg-js
//   NODE_PATH=<some-scratch-dir>/node_modules node assets/src/build-brand.mjs
//
// The identity is deliberately quiet (see docs/design/BRAND.md): a serif wordmark and a line-drawn mark, the way a
// journal would set them. The mark is the textbook picture of a fuzzy partition (low / medium / high) with one crisp
// value marked on its axis.
import { writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const ASSETS = join(dirname(fileURLToPath(import.meta.url)), '..');
const LIGHT = { ink: '#1A1A1A', soft: '#5F6368', accent: '#0072B2', bg: '#FFFFFF' };
const DARK = { ink: '#E6E8EB', soft: '#8B949E', accent: '#4A9EDB', bg: '#0D1117' };
const SANS = `Helvetica, Arial, 'Liberation Sans', sans-serif`;
const n = v => (Math.round(v * 100) / 100).toString();

// "Lotfi" set in STIX Two Text Semibold (SIL Open Font License 1.1) at 100 units per em, baseline at y = 0, converted
// to outlines so the wordmark renders identically everywhere. Cap height 65.7, advance 217.2.
const WORD = 'M60.80-20.50L57.90 0L3.70 0L3.70-3.80Q7.80-3.80 9.80-4.50Q11.80-5.20 12.40-7.20Q13-9.20 13-13.10L13-52.20Q13-56 12.40-58.10Q11.80-60.20 9.85-61.05Q7.90-61.90 3.80-61.90L3.80-65.70L35.60-65.70L35.60-61.90Q31.40-61.90 29.30-61.05Q27.20-60.20 26.50-58.10Q25.80-56 25.80-52.10L25.80-11.10Q25.80-7.50 27.35-6.45Q28.90-5.40 33.30-5.40L38.90-5.40Q43.40-5.40 46.25-6.10Q49.10-6.80 50.90-8.55Q52.70-10.30 53.90-13.20Q55.10-16.10 56.40-20.50L60.80-20.50M89.30 1Q78 1 71.90-5.20Q65.80-11.40 65.80-24.10Q65.80-31.20 68.45-36.70Q71.10-42.20 76.40-45.35Q81.70-48.50 89.50-48.50Q100.90-48.50 106.85-42.15Q112.80-35.80 112.80-24.90Q112.80-16.50 109.95-10.70Q107.10-4.90 101.90-1.95Q96.70 1 89.30 1M89.60-3.60Q93.20-3.60 95.45-5.70Q97.70-7.80 98.75-12.35Q99.80-16.90 99.80-24.20Q99.80-33.60 97.15-38.85Q94.50-44.10 88.80-44.10Q83.70-44.10 81.25-39.15Q78.80-34.20 78.80-25.20Q78.80-14 81.50-8.75Q84.20-3.50 89.60-3.60M149.30-10.40L151.60-8Q149.70-5.30 147.70-3.20Q145.70-1.10 142.90 0.10Q140.10 1.30 135.60 1.30Q130.10 1.30 127.40-1.85Q124.70-5 124.70-12.90L124.70-41.40L118.70-41.40L118.70-44.90Q122.60-47.40 125.90-51.20Q129.20-55 132.10-61.30L136.80-61.30L136.80-46.80L148.80-46.80L148.80-41.40L136.80-41.40L136.80-16.10Q136.80-10.70 137.85-8.75Q138.90-6.80 141.70-6.80Q144.40-6.80 145.95-7.75Q147.50-8.70 149.30-10.40M183.70-3.60L183.70 0L152.70 0L152.70-3.60Q156.50-3.60 158.30-4.20Q160.10-4.80 160.75-6.80Q161.40-8.80 161.40-12.80L161.40-41.40L153.50-41.40L153.50-46.80L161.40-46.80Q161.50-50.40 161.70-53.10Q161.90-56.60 162.90-59.30Q163.90-62 166.10-64.60Q168.90-68.10 172.45-69.85Q176-71.60 181.70-71.60Q185.20-71.60 188.10-70.80Q191-70 192.70-68.25Q194.40-66.50 194.40-63.50Q194.40-60.80 192.75-59.60Q191.10-58.40 189.20-58.40Q187.10-58.40 185.85-59.55Q184.60-60.70 183.30-63.10Q182.10-65.40 181.05-66.25Q180-67.10 178.50-67.10Q175.60-67.10 174.55-64.60Q173.50-62.10 173.50-56.10L173.50-46.80L185.90-46.80L185.90-41.40L173.50-41.40L173.50-12.80Q173.50-8.90 174.30-6.95Q175.10-5 177.30-4.30Q179.50-3.60 183.70-3.60M215.20-3.60L215.20 0L188.20 0L188.20-3.60Q191.60-3.60 193.10-4.15Q194.60-4.70 195.10-6.30Q195.60-7.90 195.60-10.70L195.60-37.10Q195.60-40.40 194.30-41.15Q193-41.90 190.80-41.90Q189.80-41.90 189-41.80L188.20-41.70L188.20-45.40L202.30-48.20L207.70-48.20L207.70-10.90Q207.70-8 208.20-6.40Q208.70-4.80 210.30-4.20Q211.90-3.60 215.20-3.60M201.50-55.10Q198.20-55.10 196.25-57.05Q194.30-59 194.30-62.10Q194.30-65.10 196.20-67.10Q198.10-69.10 201.50-69.10Q205-69.10 206.85-67.15Q208.70-65.20 208.70-62.10Q208.70-59 206.85-57.05Q205-55.10 201.50-55.10';
const CAP = 65.7, WORD_WIDTH = 215.2, MARK_W = 140, GAP = 28;

/** The mark in a MARK_W x CAP box whose bottom edge is the axis: a three-term fuzzy partition and one crisp value. */
function mark({ ink, accent }, stroke) {
  const top = 3, base = CAP, half = stroke / 2, right = n(MARK_W - half);
  const a = 32, b = MARK_W / 2, c = MARK_W - 32;                                   // feet and peak of the middle term
  const line = (d, colour) => `<path d="${d}" fill="none" stroke="${colour}" stroke-width="${n(stroke)}" stroke-linecap="round" stroke-linejoin="round"/>`;
  return line(`M${half} ${top}H${a}L${b} ${base}`, ink)                            // low: left shoulder
    + line(`M${a} ${base}L${b} ${top}L${c} ${base}`, ink)                          // medium: triangle
    + line(`M${b} ${base}L${c} ${top}H${right}`, ink)                              // high: right shoulder
    + line(`M${half} ${base}H${right}`, ink)                                       // axis
    + line(`M${n(b + 15)} ${n(top - 6)}V${base}`, accent);                         // the crisp value
}

function wordmark(theme) {
  const pad = 10, top = 12;
  const w = pad + MARK_W + GAP + WORD_WIDTH + pad, h = top + CAP + 14;
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${n(w)} ${n(h)}" width="${n(w)}" height="${n(h)}" role="img" aria-label="Lotfi"><title>Lotfi</title>`
    + `<g transform="translate(${pad} ${top})">${mark(theme, 4.4)}</g>`
    + `<path transform="translate(${pad + MARK_W + GAP} ${n(top + CAP)})" d="${WORD}" fill="${theme.ink}"/></svg>`;
}

function icon(theme) {
  const s = 1.5, w = MARK_W * s, h = CAP * s;
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256" role="img" aria-label="Lotfi"><title>Lotfi</title>`
    + `<rect width="256" height="256" fill="${theme.bg}"/>`
    + `<g transform="translate(${n((256 - w) / 2)} ${n((256 - h) / 2 + 5)}) scale(${s})">${mark(theme, 7)}</g></svg>`;
}

function socialPreview(theme) {
  const W = 1280, H = 640, s = 2.4;
  const wmW = (MARK_W + GAP + WORD_WIDTH) * s, x = (W - wmW) / 2, y = 190;
  const text = (ty, str, size, fill) => `<text x="${W / 2}" y="${ty}" text-anchor="middle" font-family="${SANS}" font-size="${size}" fill="${fill}">${str}</text>`;
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${W} ${H}" width="${W}" height="${H}" role="img" aria-label="Lotfi: exact fuzzy inference for .NET, Unity and Unreal Engine">`
    + `<rect width="${W}" height="${H}" fill="${theme.bg}"/>`
    + `<g transform="translate(${n(x)} ${y}) scale(${s})">${mark(theme, 4.4)}<path transform="translate(${MARK_W + GAP} ${CAP})" d="${WORD}" fill="${theme.ink}"/></g>`
    + text(452, 'Exact fuzzy inference for .NET, Unity and Unreal Engine', 34, theme.ink)
    + text(506, 'Analytic defuzzification \u00B7 FuzzyLite .fll and MATLAB .fis files \u00B7 allocation-free \u00B7 MIT', 22, theme.soft)
    + `</svg>`;
}

const svgs = {
  'logo.svg': icon(LIGHT),
  'logo-wordmark-light.svg': wordmark(LIGHT),
  'logo-wordmark-dark.svg': wordmark(DARK),
};
for (const [name, svg] of Object.entries(svgs)) writeFileSync(join(ASSETS, name), svg + '\n');
console.log(`wrote ${Object.keys(svgs).join(', ')}`);

let Resvg;
try { ({ Resvg } = createRequire(import.meta.url)('@resvg/resvg-js')); } catch { /* optional */ }
if (Resvg) {
  const png = (svg, width) => new Resvg(svg, { fitTo: { mode: 'width', value: width }, font: { loadSystemFonts: true } }).render().asPng();
  writeFileSync(join(ASSETS, 'icon.png'), png(svgs['logo.svg'], 512));
  writeFileSync(join(ASSETS, 'social-preview.png'), png(socialPreview(LIGHT), 1280));
  console.log('wrote icon.png, social-preview.png');
} else {
  console.log('PNG rendering skipped: @resvg/resvg-js not found (see the header of this script).');
}