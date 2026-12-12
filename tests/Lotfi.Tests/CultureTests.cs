using System.Globalization;
using Lotfi.Tests.Support;

namespace Lotfi.Tests;

public class CultureTests
{
    [Fact]
    public void EverythingIsCultureInvariant_UnderPolishCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        var previousUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pl-PL");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("pl-PL");
            Assert.Equal("0,5", 0.5.ToString(CultureInfo.CurrentCulture));

            var system = Systems.Rich();
            Assert.Contains("with 0.7", system.Rules[1].Text, StringComparison.Ordinal);
            Assert.Contains("then steer is right with 0.5", system.Rules[4].Text, StringComparison.Ordinal);
            Assert.Equal("Trapezoid 0.5 0.8 1 1 0.9", system.Outputs["brake"].Terms["hard"].Function.ToString());
            Assert.Equal("[(0, 0.25), (1.5, 0)]", PiecewiseLinear.FromPoints((0, 0.25), (1.5, 0)).ToString());

            var report = system.Explain([30.5, 5.25]).ToString();
            Assert.Contains("distance = 30.5", report, StringComparison.Ordinal);
            Assert.Contains("speed = 5.25", report, StringComparison.Ordinal);
            Assert.DoesNotContain("30,5", report, StringComparison.Ordinal);

            var weighted = FuzzySystem.Mamdani()
                .Input("x", 0, 1, v => v.Ramp("r", 0, 1))
                .Output("y", 0, 1, v => v.Triangle("t", 0, 0.5, 1))
                .Rule("if x is r then y is t with 0.25")
                .Build();
            Assert.Equal(0.25, weighted.Rules[0].Weight);

            var error = Assert.Throws<FuzzyDefinitionException>(() =>
                FuzzySystem.Mamdani().Input("x", 0, 1, v => v.Triangle("t", 0.5, 0.25, 1)).Build());
            Assert.Contains("a = 0.5, b = 0.25", error.Message, StringComparison.Ordinal);
            Assert.Equal(CultureInfo.GetCultureInfo("pl-PL"), CultureInfo.CurrentCulture);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            CultureInfo.CurrentUICulture = previousUi;
        }
    }
}
