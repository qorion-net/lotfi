using System;
using System.Collections.Generic;
using Lotfi.IO;

namespace Lotfi.Conformance;

/// <summary>
/// Systems built with the C# API and written with <see cref="FisFormat.Write"/> into
/// <c>conformance/models/written-by-lotfi/</c>. <c>generators/matlab_gen.py</c> has MATLAB read those files with
/// <c>readfis</c> (any warning fails the generator) and evaluate them with <c>evalfis</c>; the resulting
/// <c>matlab-reads-lotfi-*</c> golden files are replayed like every other suite. <c>Lotfi.GoldenGen fis-export</c>
/// writes the files, and a conformance test checks that the committed files are exactly what the writer produces now.
/// </summary>
/// <remarks>
/// Together the systems use every membership function the <c>.fis</c> writer supports (Ramp as <c>linsmf</c> and
/// <c>linzmf</c>, shoulders with equal parameters), the operators that MATLAB has built in (<c>min prod max probor
/// sum</c>), every defuzzifier, negation, weights, rules that leave an input or an output out, <c>and</c> and
/// <c>or</c> rules, display names that are not identifiers, and every Lotfi directive. The inputs use
/// <see cref="OutOfRangePolicy.Allow"/> (MATLAB's behaviour), except in <c>export_directives</c>, which keeps the
/// builder's default and whose cases stay inside the ranges.
/// </remarks>
internal static class FisExports
{
    /// <summary>The folder of the written files, relative to the conformance folder.</summary>
    public const string Folder = "models/written-by-lotfi";

    /// <summary>Every exported system with its file name (without <c>.fis</c>).</summary>
    /// <returns>The systems, in a fixed order.</returns>
    public static IReadOnlyList<(string Name, FuzzySystem System)> All() =>
    [
        ("export_mamdani", Climate(FuzzySystem.Mamdani(), Defuzzifier.Centroid(Integration.Riemann(101))).Build()),
        ("export_ops", Climate(FuzzySystem.Mamdani(), Defuzzifier.Bisector(Integration.Riemann(101)))
            .And(TNorm.AlgebraicProduct).Or(SNorm.AlgebraicSum).Implication(TNorm.AlgebraicProduct).Aggregation(SNorm.UnboundedSum).Build()),
        ("export_mom", Climate(FuzzySystem.Mamdani(), Defuzzifier.MeanOfMaxima(Integration.Riemann(101)))
            .Aggregation(SNorm.AlgebraicSum).Build()),
        ("export_som", Climate(FuzzySystem.Mamdani(), Defuzzifier.SmallestOfMaxima(Integration.Riemann(101))).Build()),
        ("export_lom", Climate(FuzzySystem.Mamdani(), Defuzzifier.LargestOfMaxima(Integration.Riemann(101)))
            .And(TNorm.AlgebraicProduct).Implication(TNorm.Minimum).Build()),
        ("export_sugeno", Dispatch(FuzzySystem.Sugeno().And(TNorm.Minimum).Or(SNorm.Maximum), Defuzzifier.WeightedAverage, everyOutput: true).Build()),
        ("export_sugeno_wtsum", Dispatch(FuzzySystem.Sugeno(), Defuzzifier.WeightedSum, everyOutput: false).Build()),
        ("export_directives", Directives()),
    ];

    /// <summary>A Mamdani climate controller with three inputs and two outputs.</summary>
    private static FuzzySystemBuilder Climate(FuzzySystemBuilder builder, Defuzzifier defuzzifier) =>
        builder
            .Named("climate")
            .Defuzzifier(defuzzifier)
            .Input("room_temperature", 10, 30, v => v.DisplayName("room temperature").OutOfRange(OutOfRangePolicy.Allow)
                .Ramp("too_cold", 18, 12).TermDisplayName("too_cold", "too cold")
                .Triangle("mild", 15, 20, 25)
                .Trapezoid("warm", 22, 26, 30, 30))
            .Input("humidity", 0, 100, v => v.OutOfRange(OutOfRangePolicy.Allow)
                .Gaussian("dry", 20, 12)
                .Bell("normal", 50, 20, 2.5)
                .Sigmoid("wet", 75, 0.2))
            .Input("wind", 0, 20, v => v.OutOfRange(OutOfRangePolicy.Allow)
                .ZShape("calm", 2, 8)
                .GaussianProduct("breezy", 6, 1.5, 10, 2.5)
                .SShape("stormy", 10, 18))
            .Output("heating", 0, 100, v => v
                .Trapezoid("none", 0, 0, 10, 30)
                .Triangle("some", 20, 45, 70)
                .Ramp("full", 60, 100))
            .Output("air_flow", 0, 1, v => v.DisplayName("air flow")
                .PiShape("low", 0, 0.1, 0.3, 0.5)
                .SigmoidProduct("mid", 0.3, 25, -25, 0.7)
                .SigmoidDifference("high", 0.6, 30, 30, 0.95))
            .Rules("""
                if room_temperature is too_cold then heating is full
                if room_temperature is mild and humidity is normal then heating is some and air_flow is mid
                if room_temperature is warm or wind is calm then heating is none and air_flow is high
                if room_temperature is not too_cold and humidity is wet then air_flow is high with 0.7
                if humidity is dry and wind is not stormy then heating is some with 0.4
                if wind is breezy then air_flow is low
                if room_temperature is warm and humidity is not dry and wind is stormy then air_flow is mid
                """);

    /// <summary>
    /// A Sugeno dispatcher with constant and linear terms on two outputs. With <paramref name="everyOutput"/> every rule
    /// concludes both outputs: MATLAB counts a fired rule that leaves an output out in that output's weighted average
    /// (deviation list, <c>matlab-sugeno-rule-without-output-*</c>), which would hide most values of the wtaver suite.
    /// </summary>
    private static FuzzySystemBuilder Dispatch(FuzzySystemBuilder builder, Defuzzifier defuzzifier, bool everyOutput) =>
        builder
            .Named("dispatch")
            .Defuzzifier(defuzzifier)
            .Input("demand", 0, 100, v => v.OutOfRange(OutOfRangePolicy.Allow)
                .Trapezoid("low", 0, 0, 20, 45)
                .Triangle("medium", 25, 50, 75)
                .Trapezoid("high", 55, 80, 100, 100))
            .Input("price", -20, 180, v => v.OutOfRange(OutOfRangePolicy.Allow)
                .Ramp("cheap", 60, 0)
                .Ramp("dear", 40, 150))
            .Input("reserve", 0, 1, v => v.OutOfRange(OutOfRangePolicy.Allow)
                .Gaussian("empty", 0, 0.25)
                .Sigmoid("full", 0.6, 12))
            .Output("power", -50, 150, v => v
                .Constant("off", 0)
                .Linear("boost", [2, -0.25, 30], 10)
                .Constant("cut", -40))
            .Output("fanspeed", 0, 3000, v => v
                .Constant("slow", 400)
                .Linear("fast", [20, 2.5, 600], 150))
            .Rules(everyOutput
                ? """
                  if demand is low and price is cheap then power is off and fanspeed is slow
                  if demand is medium then power is boost and fanspeed is slow
                  if demand is high and price is dear then power is cut and fanspeed is fast
                  if demand is high or reserve is empty then power is boost and fanspeed is fast with 0.6
                  if price is not cheap and reserve is full then power is boost and fanspeed is slow with 0.3
                  if demand is not low and price is cheap and reserve is not empty then power is boost and fanspeed is slow
                  """
                : """
                  if demand is low and price is cheap then power is off and fanspeed is slow
                  if demand is medium then power is boost
                  if demand is high and price is dear then power is cut and fanspeed is fast
                  if demand is high or reserve is empty then fanspeed is fast with 0.6
                  if price is not cheap and reserve is full then power is boost with 0.3
                  if demand is not low and price is cheap and reserve is not empty then power is boost and fanspeed is slow
                  """);

    /// <summary>A system that needs every Lotfi directive of the <c>.fis</c> format.</summary>
    private static FuzzySystem Directives() =>
        FuzzySystem.Mamdani()
            .Named("directives")
            .Input("x", 0, 10, v => v.Ramp("low", 10, 0).Ramp("high", 0, 10))
            .Input("y", 0, 1, v => v.OutOfRange(OutOfRangePolicy.Throw).Triangle("wide", -1, 0.5, 2))
            .Output("z", 0, 50, v => v.Defuzzifier(Defuzzifier.Centroid(Integration.Riemann(1001))).Default(7).ClampToRange()
                .Triangle("small", 0, 10, 25)
                .Triangle("large", 20, 40, 50))
            .Rules("""
                if x is low and y is wide then z is small
                if x is high then z is large
                """)
            .Build();

    /// <summary>The file name of an exported system.</summary>
    /// <param name="name">The system's name in <see cref="All"/>.</param>
    /// <returns>The path relative to the conformance folder.</returns>
    public static string PathOf(string name) => $"{Folder}/{name}.fis";

    /// <summary>The <c>.fis</c> text of an exported system (LF line endings).</summary>
    /// <param name="system">The system.</param>
    /// <returns>The text.</returns>
    public static string Text(FuzzySystem system) => FisFormat.Write(system ?? throw new ArgumentNullException(nameof(system)));
}
