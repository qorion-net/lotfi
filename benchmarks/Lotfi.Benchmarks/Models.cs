using System;
using System.Globalization;
using System.Text;

namespace Lotfi.Benchmarks;

/// <summary>The systems shared by the benchmarks and the accuracy report.</summary>
internal static class Models
{
    public const string TipperRules = """
        if service is poor or food is rancid then tip is cheap
        if service is good then tip is average
        if service is excellent or food is delicious then tip is generous
        """;

    /// <summary>SPEC section 2.1 tipper: Gaussian inputs, triangular outputs. Default defuzzifier unless given.</summary>
    public static FuzzySystemBuilder TipperBuilder(Defuzzifier? defuzzifier = null)
    {
        var b = FuzzySystem.Mamdani()
            .Input("service", 0, 10, v => v
                .Gaussian("poor", center: 0, sigma: 1.5)
                .Gaussian("good", center: 5, sigma: 1.5)
                .Gaussian("excellent", center: 10, sigma: 1.5))
            .Input("food", 0, 10, v => v
                .Trapezoid("rancid", 0, 0, 1, 3)
                .Trapezoid("delicious", 7, 9, 10, 10))
            .Output("tip", 0, 30, v => v
                .Triangle("cheap", 0, 5, 10)
                .Triangle("average", 10, 15, 20)
                .Triangle("generous", 20, 25, 30))
            .Rules(TipperRules);
        return defuzzifier is null ? b : b.Defuzzifier(defuzzifier);
    }

    public static FuzzySystem Tipper(Integration? integration = null) =>
        TipperBuilder(integration is null ? null : Defuzzifier.Centroid(integration)).Build();

    /// <summary>Game-AI style: 3 inputs x 3 terms, 2 outputs, 15 rules.</summary>
    public static FuzzySystemBuilder GameAiBuilder(Defuzzifier? defuzzifier = null)
    {
        var b = FuzzySystem.Mamdani()
            .Input("distance", 0, 100, v => v
                .Trapezoid("near", 0, 0, 10, 30)
                .Triangle("mid", 10, 40, 70)
                .Trapezoid("far", 50, 80, 100, 100))
            .Input("health", 0, 100, v => v
                .Trapezoid("low", 0, 0, 20, 45)
                .Gaussian("medium", 50, 15)
                .Trapezoid("high", 55, 80, 100, 100))
            .Input("ammo", 0, 30, v => v
                .Triangle("low", 0, 0, 10)
                .Triangle("medium", 5, 12, 20)
                .Trapezoid("high", 15, 22, 30, 30))
            .Output("aggression", 0, 1, v => v
                .Triangle("passive", 0, 0, 0.4)
                .Triangle("cautious", 0.2, 0.5, 0.8)
                .Triangle("aggressive", 0.6, 1, 1))
            .Output("speed", 0, 10, v => v
                .Triangle("slow", 0, 0, 5)
                .Triangle("normal", 2, 5, 8)
                .Triangle("fast", 5, 10, 10))
            .Rules("""
                if distance is near and health is low then aggression is passive and speed is fast
                if distance is near and health is medium then aggression is cautious
                if distance is near and health is high then aggression is aggressive and speed is normal
                if distance is mid and health is low then aggression is passive
                if distance is mid and health is medium and ammo is not low then aggression is cautious
                if distance is mid and health is high and ammo is high then aggression is aggressive
                if distance is far and ammo is low then aggression is passive and speed is slow
                if distance is far and health is high and ammo is medium then aggression is cautious and speed is normal
                if distance is far and ammo is high then aggression is aggressive and speed is fast
                if ammo is low and health is low then aggression is passive and speed is fast
                if health is high and ammo is high then aggression is aggressive
                if distance is near and ammo is low then speed is fast
                if distance is mid then speed is normal
                if health is low or ammo is low then speed is fast
                if distance is far and health is low then speed is slow
                """);
        return defuzzifier is null ? b : b.Defuzzifier(defuzzifier);
    }

    public static FuzzySystem GameAi(Integration? integration = null) =>
        GameAiBuilder(integration is null ? null : Defuzzifier.Centroid(integration)).Build();

    private static readonly string[] SevenNames = ["NB", "NM", "NS", "ZE", "PS", "PM", "PB"];

    public static string Controller49Rules()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 7; i++)
        {
            for (int j = 0; j < 7; j++)
            {
                int k = Math.Clamp(i + j - 3, 0, 6);
                sb.Append(CultureInfo.InvariantCulture, $"if e is {SevenNames[i]} and de is {SevenNames[j]} then u is {SevenNames[k]}\n");
            }
        }
        return sb.ToString();
    }

    private static void Sevens<T>(VariableBuilder<T> v) where T : VariableBuilder<T>
    {
        const double h = 1.0 / 3.0;
        for (int i = 0; i < 7; i++)
        {
            double c = -1 + i * h;
            v.Triangle(SevenNames[i], c - h, c, c + h);
        }
    }

    /// <summary>Fuzzy PD-style controller: 2 inputs x 7 terms, 1 output x 7 terms, 49 rules.</summary>
    public static FuzzySystemBuilder Controller49Builder(Defuzzifier? defuzzifier = null)
    {
        var b = FuzzySystem.Mamdani()
            .Input("e", -1, 1, v => Sevens(v))
            .Input("de", -1, 1, v => Sevens(v))
            .Output("u", -1, 1, v => Sevens(v))
            .Rules(Controller49Rules());
        return defuzzifier is null ? b : b.Defuzzifier(defuzzifier);
    }

    public static FuzzySystem Controller49(Integration? integration = null) =>
        Controller49Builder(integration is null ? null : Defuzzifier.Centroid(integration)).Build();

    /// <summary>Zero-order Sugeno: the tipper's Gaussian inputs with constant outputs.</summary>
    public static FuzzySystem SugenoConstants() =>
        FuzzySystem.Sugeno()
            .Input("service", 0, 10, v => v
                .Gaussian("poor", 0, 1.5).Gaussian("good", 5, 1.5).Gaussian("excellent", 10, 1.5))
            .Input("food", 0, 10, v => v
                .Trapezoid("rancid", 0, 0, 1, 3).Trapezoid("delicious", 7, 9, 10, 10))
            .Output("tip", 0, 30, v => v
                .Constant("cheap", 5).Constant("average", 15).Constant("generous", 25))
            .Rules(TipperRules)
            .Build();

    /// <summary>First-order Sugeno: linear consequents in (service, food).</summary>
    public static FuzzySystem SugenoLinear() =>
        FuzzySystem.Sugeno()
            .Input("service", 0, 10, v => v
                .Gaussian("poor", 0, 1.5).Gaussian("good", 5, 1.5).Gaussian("excellent", 10, 1.5))
            .Input("food", 0, 10, v => v
                .Trapezoid("rancid", 0, 0, 1, 3).Trapezoid("delicious", 7, 9, 10, 10))
            .Output("tip", 0, 30, v => v
                .Linear("cheap", [0.2, 0.3], 2)
                .Linear("average", [0.8, 0.5], 8)
                .Linear("generous", [1.2, 0.8], 14))
            .Rules(TipperRules)
            .Build();

    /// <summary>Tsukamoto: the tipper with monotonic consequents (Z-shape, sigmoid, S-shape).</summary>
    public static FuzzySystem Tsukamoto() =>
        FuzzySystem.Tsukamoto()
            .Input("service", 0, 10, v => v
                .Gaussian("poor", 0, 1.5).Gaussian("good", 5, 1.5).Gaussian("excellent", 10, 1.5))
            .Input("food", 0, 10, v => v
                .Trapezoid("rancid", 0, 0, 1, 3).Trapezoid("delicious", 7, 9, 10, 10))
            .Output("tip", 0, 30, v => v
                .ZShape("cheap", 0, 15)
                .Sigmoid("average", 15, 0.5)
                .SShape("generous", 15, 30))
            .Rules(TipperRules)
            .Build();

    /// <summary>Deterministic pseudo-random input vectors inside each input's range (row-major, one row per point).</summary>
    public static double[] RandomInputs(FuzzySystem system, int count, int seed = 12345)
    {
        var rng = new Random(seed);
        int n = system.Inputs.Count;
        var data = new double[count * n];
        for (int i = 0; i < count; i++)
        {
            for (int j = 0; j < n; j++)
            {
                var v = system.Inputs[j];
                data[(i * n) + j] = v.Min + (rng.NextDouble() * (v.Max - v.Min));
            }
        }
        return data;
    }
}
