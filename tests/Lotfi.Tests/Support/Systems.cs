namespace Lotfi.Tests.Support;

/// <summary>Shared test systems.</summary>
internal static class Systems
{
    /// <summary>The quick-start tipper of SPEC §2.1.</summary>
    public static FuzzySystem Tipper(Integration? integration = null) =>
        FuzzySystem.Mamdani()
            .Defuzzifier(Defuzzifier.Centroid(integration))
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
            .Rules("""
                if service is poor or food is rancid then tip is cheap
                if service is good then tip is average
                if service is excellent or food is delicious then tip is generous
                """)
            .Build();

    /// <summary>A two-input, two-output system with overlapping terms, weights, hedges and parentheses.</summary>
    public static FuzzySystem Rich(TNorm? implication = null, SNorm? aggregation = null, Defuzzifier? defuzzifier = null) =>
        FuzzySystem.Mamdani()
            .Implication(implication ?? TNorm.Minimum)
            .Aggregation(aggregation ?? SNorm.Maximum)
            .Defuzzifier(defuzzifier ?? Defuzzifier.Centroid())
            .Input("distance", 0, 100, v => v
                .Trapezoid("near", double.NegativeInfinity, double.NegativeInfinity, 20, 45)
                .Triangle("medium", 25, 50, 75)
                .Trapezoid("far", 55, 80, double.PositiveInfinity, double.PositiveInfinity))
            .Input("speed", -10, 10, v => v
                .Ramp("backward", 0, -10)
                .Triangle("still", -4, 0, 4)
                .Ramp("forward", 0, 10))
            .Output("brake", 0, 1, v => v
                .Triangle("none", 0, 0, 0.3)
                .Triangle("soft", 0.1, 0.4, 0.7)
                .Trapezoid("hard", 0.5, 0.8, 1, 1, height: 0.9))
            .Output("steer", -1, 1, v => v
                .Rectangle("left", -1, -0.2)
                .Triangle("center", -0.5, 0, 0.5)
                .Rectangle("right", 0.2, 1, height: 0.8))
            .Rules("""
                # braking
                if distance is near and speed is forward then brake is hard
                if distance is medium and speed is forward then brake is soft with 0.7
                if distance is far or speed is not forward then brake is none
                if distance is very near and speed is somewhat still then brake is soft and steer is left
                // steering
                if (distance is near or distance is medium) and speed is backward then steer is right with 0.5
                if distance is far then steer is center
                if distance is extremely medium and speed is seldom forward then steer is right
                """)
            .Build();
}
