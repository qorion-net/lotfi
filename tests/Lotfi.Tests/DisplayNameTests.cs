namespace Lotfi.Tests;

public class DisplayNameTests
{
    private static FuzzySystemBuilder Builder() =>
        FuzzySystem.Mamdani()
            .Input("service", 0, 10, v => v.Triangle("poor", 0, 0, 5).Triangle("good", 0, 10, 10))
            .Output("tip", 0, 30, v => v.Triangle("low", 0, 0, 15).Triangle("high", 15, 30, 30))
            .Rules("""
                if service is poor then tip is low
                if service is good then tip is high
                """);

    [Fact]
    public void Display_names_default_to_the_names()
    {
        var system = Builder().Build();
        Assert.Equal("service", system.Inputs[0].DisplayName);
        Assert.Equal("tip", system.Outputs[0].DisplayName);
        Assert.Equal("poor", system.Inputs[0].Terms[0].DisplayName);
    }

    [Fact]
    public void Display_names_are_kept_by_the_system_and_its_builder_copy()
    {
        var system = Builder()
            .Input("service", v => v.DisplayName("Quality of service").TermDisplayName("poor", "Poor (1-3)"))
            .Output("tip", v => v.DisplayName("Tip %").TermDisplayName("high", "Generous!"))
            .Build();

        Assert.Equal("Quality of service", system.Inputs["service"].DisplayName);
        Assert.Equal("Poor (1-3)", system.Inputs["service"].Terms["poor"].DisplayName);
        Assert.Equal("good", system.Inputs["service"].Terms["good"].DisplayName);
        Assert.Equal("Tip %", system.Outputs["tip"].DisplayName);
        Assert.Equal("Generous!", system.Outputs["tip"].Terms["high"].DisplayName);

        var copy = system.ToBuilder().Build();
        Assert.Equal("Quality of service", copy.Inputs[0].DisplayName);
        Assert.Equal("Poor (1-3)", copy.Inputs[0].Terms[0].DisplayName);
        Assert.Equal("Generous!", copy.Outputs[0].Terms[1].DisplayName);
    }

    [Fact]
    public void Null_restores_the_default_and_removing_a_term_forgets_its_display_name()
    {
        var builder = Builder().Input("service", v => v.DisplayName("Quality").TermDisplayName("poor", "Poor"));
        var reset = builder.Input("service", v => v.DisplayName(null).TermDisplayName("poor", null)).Build();
        Assert.Equal("service", reset.Inputs[0].DisplayName);
        Assert.Equal("poor", reset.Inputs[0].Terms["poor"].DisplayName);

        var readded = Builder()
            .Input("service", v => v.TermDisplayName("poor", "Poor").RemoveTerm("poor").Triangle("poor", 0, 0, 4))
            .Build();
        Assert.Equal("poor", readded.Inputs[0].Terms["poor"].DisplayName);
    }

    [Fact]
    public void A_display_name_needs_an_existing_term()
    {
        var error = Assert.Throws<FuzzyDefinitionException>(() => Builder().Input("service", v => v.TermDisplayName("pooor", "x")));
        Assert.Equal("Input 'service' has no term named 'pooor'. Did you mean 'poor'?", error.Message);
    }

    [Fact]
    public void Display_names_do_not_change_rules_or_evaluation()
    {
        var plain = Builder().Build();
        var labelled = Builder()
            .Input("service", v => v.DisplayName("if then").TermDisplayName("poor", "very"))
            .Build();
        Assert.Equal(plain.Rules.Select(r => r.Text), labelled.Rules.Select(r => r.Text));
        Assert.Equal(plain.Evaluate(("service", 3.0)).Value, labelled.Evaluate(("service", 3.0)).Value);
    }
}
