using UnityEngine;

namespace Lotfi.Samples.NpcBrain
{
    /// <summary>
    /// Every look parameter of the demo in one place: the colour tokens of the repository's figures
    /// (<c>docs/design/BRAND.md</c>), the scene, the light, the camera and the panel layout. The demo is a moving figure,
    /// a sibling of the Unreal demo: a light studio, the NPC in series blue, the opponent in series vermilion, everything
    /// else grey, text in ink, no post effects.
    /// </summary>
    /// <remarks>
    /// Panel sizes are pixels of a 1280 × 720 frame and scale with the screen height, so 1920 × 1080 looks the same. At
    /// 1280 × 720 no text is smaller than 18 px and no line thinner than 2 px.
    /// </remarks>
    public static class NpcBrainPalette
    {
        /// <summary>Axes, data outlines, primary text.</summary>
        public static readonly Color Ink = Rgb(0x1A1A1A);

        /// <summary>Tick labels and the names of the distance zones.</summary>
        public static readonly Color Soft = Rgb(0x5F6368);

        /// <summary>The empty part of the rules' bars.</summary>
        public static readonly Color Grid = Rgb(0xE3E5E8);

        /// <summary>The area under the aggregated set.</summary>
        public static readonly Color Fill = Rgb(0xE9EBEE);

        /// <summary>The panel.</summary>
        public static readonly Color Panel = Color.white;

        /// <summary>The series colours in their fixed order (Okabe–Ito blue, vermilion, green): terms in declared order.</summary>
        public static readonly Color[] Series = { Rgb(0x0072B2), Rgb(0xD55E00), Rgb(0x009E73) };

        /// <summary>The NPC, always series 1.</summary>
        public static readonly Color Npc = Series[0];

        /// <summary>The opponent, always series 2.</summary>
        public static readonly Color Opponent = Series[1];

        /// <summary>
        /// The ground. The light is balanced so that a lit surface facing up shows exactly its colour, in gamma and in
        /// linear colour space.
        /// </summary>
        public static readonly Color Ground = Rgb(0xEAEBEC);

        /// <summary>The camera background, should any of it show: the ground's tone, so there is no horizon.</summary>
        public static readonly Color Background = Ground;

        /// <summary>The rings around the opponent at the boundaries of the distance terms.</summary>
        public static readonly Color Rings = Rgb(0xA9ADB2);

        /// <summary>The key light's height above the horizon in degrees (it comes from behind the camera, on the right).</summary>
        public const float SunElevation = 58f;

        /// <summary>The key light's direction around the vertical axis in degrees.</summary>
        public const float SunAzimuth = -30f;

        /// <summary>
        /// How light a surface that only the ambient light reaches looks, relative to the same surface facing up in full
        /// light (as displayed): the actors' shaded sides stay their colour, never near black.
        /// </summary>
        public const float ShadeTone = 0.6f;

        /// <summary>How light a shadow on the ground looks relative to the lit ground (as displayed): soft grey.</summary>
        public const float ShadowTone = 0.8f;

        /// <summary>The camera looks down at the arena's centre at this angle (degrees).</summary>
        public const float CameraPitch = 56f;

        /// <summary>The camera's distance from the arena's centre in metres.</summary>
        public const float CameraDistance = 46f;

        /// <summary>The camera's vertical field of view in degrees: a long lens that keeps the arena's proportions calm.</summary>
        public const float CameraFieldOfView = 30f;

        /// <summary>The actors' radius in metres.</summary>
        public const float AgentRadius = 0.55f;

        /// <summary>The actors' height in metres.</summary>
        public const float AgentHeight = 1.9f;

        /// <summary>How far the nose that shows where an actor faces sticks out of its body, in metres.</summary>
        public const float NoseLength = 0.42f;

        /// <summary>The width of the nose where it meets the body, in metres.</summary>
        public const float NoseWidth = 0.5f;

        /// <summary>The thickness of the nose, in metres.</summary>
        public const float NoseThickness = 0.2f;

        /// <summary>The height of the nose's centre above the ground, in metres.</summary>
        public const float NoseHeight = 1.25f;

        /// <summary>
        /// The width of the lines on the ground (rings, paths) in metres: at 1280 × 720 and this camera, at least 2 px even
        /// where the view foreshortens them most.
        /// </summary>
        public const float GroundLineWidth = 0.1f;

        /// <summary>Seconds of path shown behind each actor.</summary>
        public const float TrailSeconds = 3f;

        /// <summary>The gap between an actor's head and its label, in metres.</summary>
        public const float LabelLift = 0.35f;

        /// <summary>The panel layout is designed for this screen height and scaled to the actual one.</summary>
        public const float ReferenceHeight = 720f;

        /// <summary>The share of the screen width the panel covers, on the right.</summary>
        public const float PanelFraction = 0.4f;

        /// <summary>The space between the panel's edges and its content.</summary>
        public const float Margin = 28f;

        /// <summary>Tick labels, legends, degrees, rules, the centroid's label and the zone names (14 pt).</summary>
        public const float TextSize = 18.7f;

        /// <summary>Variable names, values and the actors' labels (15 pt).</summary>
        public const float TitleSize = 20f;

        /// <summary>The height of a row of text.</summary>
        public const float RowHeight = 22f;

        /// <summary>Axes, ticks, the terms' outlines, the value markers and the centroid's line.</summary>
        public const float LineWidth = 2f;

        /// <summary>The outline of the aggregated set.</summary>
        public const float SetWidth = 3.5f;

        /// <summary>The length of the ticks, outwards.</summary>
        public const float TickLength = 5f;

        /// <summary>The radius of the dots where an input's value crosses its terms.</summary>
        public const float DotRadius = 4.5f;

        /// <summary>The length of a legend's colour line.</summary>
        public const float SwatchLength = 20f;

        /// <summary>The thickness of a legend's colour line.</summary>
        public const float SwatchWidth = 4f;

        /// <summary>The vertical space an input takes: title row, plot, tick labels.</summary>
        public const float InputBlockHeight = 104f;

        /// <summary>The height of an input's plot area.</summary>
        public const float InputPlotHeight = 46f;

        /// <summary>The width of an input's legend column (colour line, term name, degree).</summary>
        public const float LegendWidth = 142f;

        /// <summary>The height of the aggregated set's plot area.</summary>
        public const float OutputPlotHeight = 92f;

        /// <summary>Rules listed: those that conclude aggression and fire, strongest first, at most this many.</summary>
        public const int RuleSlots = 3;

        /// <summary>The vertical space of a listed rule: its text and, below, its bar and activation.</summary>
        public const float RuleRowHeight = 46f;

        /// <summary>The thickness of the rules' activation bars.</summary>
        public const float BarHeight = 6f;

        /// <summary>Rules at or below this activation are not listed.</summary>
        public const double FiringThreshold = 0.01;

        /// <summary>The behaviour an aggression value stands for: below 35 flee, above 65 attack, else circle (cautiously).</summary>
        /// <param name="aggression">The aggression (0–100).</param>
        /// <returns><c>flee</c>, <c>circle</c> or <c>attack</c>.</returns>
        public static string Describe(double aggression) => aggression < 35 ? "flee" : aggression > 65 ? "attack" : "circle";

        private static Color Rgb(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    }
}
