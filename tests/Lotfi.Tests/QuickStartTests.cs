using Lotfi;
using Lotfi.Tests.Support;

namespace Lotfi.Tests;

public class QuickStartTests
{
    [Fact]
    public void QuickStart_CompilesVerbatim_AndMatchesBruteForceCentroid()
    {
        // --- SPEC §2.1, verbatim ---
        var system = FuzzySystem.Mamdani()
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

        double tip = system.Evaluate(("service", 3.0), ("food", 8.0))["tip"];
        // --- end of quick start ---

        var activations = Reference.Activations(system, [3.0, 8.0]);
        var expected = Reference.Centroid(Reference.AggregatedSet(system, "tip", activations), 0, 30);
        Assert.Equal(expected, tip, 1e-7);
        Assert.InRange(tip, 15, 25);
    }

    [Fact]
    public void QuickStart_AllOverloadsAgree()
    {
        var system = Systems.Tipper();
        var named = system.Evaluate(("service", 3.0), ("food", 8.0));
        var dictionary = system.Evaluate(new Dictionary<string, double> { ["food"] = 8.0, ["service"] = 3.0 });
        var positional = system.Evaluate([3.0, 8.0]);
        var outputs = new double[1];
        system.Evaluate([3.0, 8.0], outputs);
        var workspaceOutputs = new double[1];
        system.Evaluate([3.0, 8.0], workspaceOutputs, system.CreateWorkspace());

        Assert.Equal(named.Value, dictionary.Value);
        Assert.Equal(named.Value, positional.Value);
        Assert.Equal(named.Value, outputs[0]);
        Assert.Equal(named.Value, workspaceOutputs[0]);
        Assert.Equal(named, positional);
        Assert.Equal(named.Value, named[0]);
        Assert.Equal(named.Value, named.ToDictionary()["tip"]);
        Assert.Equal([("tip", named.Value)], named.ToList());
    }
}
