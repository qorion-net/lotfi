using UnityEditor;
using UnityEngine;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// The colours of the plots: the tokens of the repository's <c>docs/design/BRAND.md</c> for the editor's theme.
    /// Lotfi's palette appears only here; everything around the plots uses the editor's own styles.
    /// </summary>
    internal sealed class PlotColors
    {
        private static readonly PlotColors Light = new PlotColors(
            ink: Rgb(0x1A1A1A),
            soft: Rgb(0x5F6368),
            surface: Rgb(0xC8C8C8),
            series: new[] { Rgb(0x0072B2), Rgb(0xD55E00), Rgb(0x009E73) });

        private static readonly PlotColors Dark = new PlotColors(
            ink: Rgb(0xD8DCE1),
            soft: Rgb(0x8B949E),
            surface: Rgb(0x383838),
            series: new[] { Rgb(0x4A9EDB), Rgb(0xE66F3D), Rgb(0x1FAE8C) });

        private readonly Color[] _series;

        private PlotColors(Color ink, Color soft, Color surface, Color[] series)
        {
            Ink = ink;
            Soft = soft;
            Surface = surface;
            _series = series;

            // BRAND's grid and fill tokens are drawn for white and #0D1117 figures; on the editor's grey the same faint
            // line and neutral area are mixes of ink and the editor's surface.
            Grid = Color.Lerp(surface, ink, 0.12f);
            Fill = Color.Lerp(surface, ink, 0.16f);
        }

        /// <summary>The colours for the editor's current skin.</summary>
        public static PlotColors Current => EditorGUIUtility.isProSkin ? Dark : Light;

        /// <summary>Axes, ticks, data outlines and primary text.</summary>
        public Color Ink { get; }

        /// <summary>Tick labels and secondary text.</summary>
        public Color Soft { get; }

        /// <summary>The surface the plots are drawn on (the editor's window background).</summary>
        public Color Surface { get; }

        /// <summary>Reference lines.</summary>
        public Color Grid { get; }

        /// <summary>The neutral area under an aggregated set.</summary>
        public Color Fill { get; }

        /// <summary>The series colour of the term at <paramref name="index"/>: blue, vermilion, green, then again with another line style.</summary>
        public Color Series(int index) => _series[((index % _series.Length) + _series.Length) % _series.Length];

        /// <summary>
        /// The dash pattern of the term at <paramref name="index"/>, BRAND's second cue once the three colours repeat:
        /// solid for the first three terms, dashed for the next three, dotted after that.
        /// </summary>
        public static (float Dash, float Gap) Pattern(int index) => (index / 3) switch
        {
            0 => (0f, 0f),
            1 => (4f, 3f),
            _ => (1.5f, 2.5f),
        };

        private static Color Rgb(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
    }
}
