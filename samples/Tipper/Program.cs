// Lotfi quick start: the classic restaurant tipping problem.
//
//   dotnet run --project samples/Tipper
//
// Two inputs (service and food quality, both 0..10) decide one output (the tip, 0..30 percent).

using System;
using System.Globalization;
using System.IO;
using Lotfi;
using static Lotfi.RuleBuilder;

// Make every number print the same on every machine (the output of this sample is deterministic).
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// 1. Build the system --------------------------------------------------------------------------------------------
// Terms are declared with a fluent builder; the rules are plain text. Build() validates everything and returns an
// immutable, thread-safe FuzzySystem.
FuzzySystem tipper = FuzzySystem.Mamdani()
    .Named("tipper")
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

// 2. Evaluate ----------------------------------------------------------------------------------------------------
Console.WriteLine("== Evaluate");
foreach (var (service, food) in new[] { (3.0, 8.0), (9.0, 2.0), (5.0, 5.0), (0.0, 0.0) })
{
    double tip = tipper.Evaluate(("service", service), ("food", food))["tip"];
    Console.WriteLine($"service {service,4}  food {food,4}  ->  tip {tip:0.000}%");
}

// 3. Explain: why did the system answer that? --------------------------------------------------------------------
Console.WriteLine();
Console.WriteLine("== Explain (service 3, food 8)");
Console.WriteLine(tipper.Explain(("service", 3.0), ("food", 8.0)));

// 4. Exact versus sampled ----------------------------------------------------------------------------------------
// By default the centroid is computed analytically from the piecewise-linear aggregated set: no resolution knob.
// Other tools sample the output range instead, so their answer depends on the grid. Lotfi can imitate them
// (Midpoint = FuzzyLite, Riemann = MATLAB's evalfis, Trapezoid = scikit-fuzzy) when you need
// identical numbers.
Console.WriteLine();
Console.WriteLine("== Exact vs sampled (service 3, food 8)");
double exact = tipper.Evaluate(("service", 3.0), ("food", 8.0)).Value;
Console.WriteLine($"exact (default)         {exact:0.000000}");
foreach (int n in new[] { 10, 100, 1000 })
{
    FuzzySystem sampled = tipper.ToBuilder().Defuzzifier(Defuzzifier.Centroid(Integration.Midpoint(n))).Build();
    double value = sampled.Evaluate(("service", 3.0), ("food", 8.0)).Value;
    Console.WriteLine($"Midpoint({n,4})         {value:0.000000}   error {Math.Abs(value - exact):0.00e+00}");
}

// 5. Zero-allocation hot path ------------------------------------------------------------------------------------
// Positional spans and a per-thread workspace: nothing is allocated per call once the workspace exists.
Console.WriteLine();
Console.WriteLine("== Span API");
FuzzyWorkspace workspace = tipper.CreateWorkspace();
ReadOnlySpan<double> inputs = [3.0, 8.0];     // declared input order: service, food
Span<double> outputs = stackalloc double[tipper.Outputs.Count];
tipper.Evaluate(inputs, outputs, workspace);
Console.WriteLine($"tip = {outputs[0]:0.000000}");

// 6. Typed rules: no strings to parse ----------------------------------------------------------------------------
// The same rule base, built from code (handy for generated or tuned rules). Rules can carry a weight.
FuzzySystem typed = tipper.ToBuilder()
    .ClearRules()
    .Rule(When(Is("service", "poor") | Is("food", "rancid")).Then("tip", "cheap"))
    .Rule(When(Is("service", "good")).Then("tip", "average"))
    .Rule(When(Is("service", "excellent") | Is("food", "delicious")).Then("tip", "generous"))
    .Build();
Console.WriteLine();
Console.WriteLine("== Typed rules");
Console.WriteLine($"tip = {typed.Evaluate(("service", 3.0), ("food", 8.0)).Value:0.000000}   (same as the text rules)");
Console.WriteLine($"rule 1 reads: {typed.Rules[0].Text}");

// 7. Files: FuzzyLite (.fll) and MATLAB (.fis) ------------------------------------------------------------------
// Models round-trip through both formats as text; Save/Load pick the format from the file extension.
Console.WriteLine();
Console.WriteLine("== FuzzyLite .fll");
string fll = tipper.ToFll();
foreach (string line in fll.Split('\n')[..12])
{
    Console.WriteLine("  " + line.TrimEnd('\r'));
}

Console.WriteLine("  ...");
FuzzySystem fromFll = FuzzySystem.FromFll(fll);
Console.WriteLine($"read back from .fll: tip = {fromFll.Evaluate(("service", 3.0), ("food", 8.0)).Value:0.000000}");

// A .fis file carries evalfis semantics, so the imported model samples the same way (Riemann, 101 points).
// Ask for the exact answer instead with the read option below.
string fis = tipper.ToFis();
FuzzySystem fromFis = FuzzySystem.FromFis(fis, new Lotfi.IO.FisReadOptions { Integration = Integration.Auto });
Console.WriteLine($"read back from .fis: tip = {fromFis.Evaluate(("service", 3.0), ("food", 8.0)).Value:0.000000}");

string path = Path.Combine(Path.GetTempPath(), "lotfi-tipper-sample.fll");
tipper.Save(path);
FuzzySystem loaded = FuzzySystem.Load(path);
File.Delete(path);
Console.WriteLine($"saved and loaded:    tip = {loaded.Evaluate(("service", 3.0), ("food", 8.0)).Value:0.000000}");
