using Xunit;

namespace Lotfi.Tests;

/// <summary>
/// A range whose width overflows the grid arithmetic used to build silently and then return the output's default for
/// every input (found while porting the adaptive interpolation to C++).
/// </summary>
public class WideRangeTests
{
    [Fact]
    public void RangeTooWideToComputeWith_IsRejectedWhenDeclared()
    {
        var error = Assert.Throws<FuzzyDefinitionException>(() => FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.Ramp("up", 0, 1))
            .Output("y", -1e306, 2e306, v => v.Gaussian("g", 0, 1)));

        Assert.Contains("too wide", error.Message, System.StringComparison.Ordinal);
        Assert.Contains("'y'", error.Message, System.StringComparison.Ordinal);
    }

    [Fact]
    public void VeryWideButComputableRange_StillWorks()
    {
        var system = FuzzySystem.Mamdani()
            .Input("x", 0, 1, v => v.Ramp("up", 0, 1))
            .Output("y", -1e300, 1e300, v => v.Triangle("t", -1e300, 0, 1e300))
            .Rule("if x is up then y is t")
            .Build();

        Assert.Equal(0.0, system.Evaluate(("x", 1.0)).Value, 3);
    }
}
