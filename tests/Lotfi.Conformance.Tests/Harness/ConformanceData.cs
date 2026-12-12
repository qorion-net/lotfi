using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lotfi.IO;

namespace Lotfi.Conformance;

/// <summary>Locates the conformance folder (golden files, models, deviation list) and loads its models.</summary>
internal sealed class ConformanceData
{
    private readonly Dictionary<string, GoldenSuite> _suites = new(StringComparer.Ordinal);

    /// <summary>Opens a conformance folder.</summary>
    /// <param name="root">The folder that holds <c>golden/</c>, <c>models/</c> and <c>deviations.json</c>.</param>
    public ConformanceData(string root)
    {
        Root = root;
        if (!Directory.Exists(Path.Combine(root, "golden")))
        {
            throw new DirectoryNotFoundException($"No golden/ folder under '{root}'.");
        }
    }

    /// <summary>The conformance folder.</summary>
    public string Root { get; }

    /// <summary>The golden folder.</summary>
    public string GoldenFolder => Path.Combine(Root, "golden");

    /// <summary>The names of every suite, ordinal order.</summary>
    public IReadOnlyList<string> SuiteNames() =>
        Directory.EnumerateFiles(GoldenFolder, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .Select(n => n!)
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>Loads (and caches) a suite.</summary>
    /// <param name="name">The suite name.</param>
    /// <returns>The suite.</returns>
    public GoldenSuite Suite(string name)
    {
        lock (_suites)
        {
            if (!_suites.TryGetValue(name, out var suite))
            {
                suite = GoldenSuite.Load(Path.Combine(GoldenFolder, name + ".json"));
                _suites.Add(name, suite);
            }

            return suite;
        }
    }

    /// <summary>The deviation list (<c>deviations.json</c>).</summary>
    public DeviationList Deviations() => DeviationList.Load(Path.Combine(Root, "deviations.json"));

    /// <summary>
    /// The integration a suite asks for, passed to the reader: <c>null</c> keeps the model's own integration (Sugeno,
    /// Tsukamoto, probes, and per-output resolutions taken from the model).
    /// </summary>
    /// <param name="suite">The suite.</param>
    /// <returns>The integration override.</returns>
    public static Integration? IntegrationOf(GoldenSuite suite)
    {
        if (suite.CompareExact)
        {
            return Integration.Exact;
        }

        return suite.IntegrationKind switch
        {
            "midpoint" when suite.Resolution is { } n => Integration.Midpoint(n),
            "riemann" => Integration.Riemann(suite.Resolution ?? throw Missing(suite)),
            "trapezoid" => Integration.Trapezoid(suite.Resolution ?? throw Missing(suite)),
            "exact" => Integration.Exact,
            "auto" => Integration.Auto,
            "midpoint" or "none" or "model" => null,
            _ => throw new InvalidDataException($"{suite.Name}: unknown integration kind '{suite.IntegrationKind}'."),
        };

        static InvalidDataException Missing(GoldenSuite suite) => new($"{suite.Name}: the integration has no resolution.");
    }

    /// <summary>Loads the suite's model through the public IO API with the suite's integration.</summary>
    /// <param name="suite">The suite.</param>
    /// <returns>The system.</returns>
    public FuzzySystem LoadModel(GoldenSuite suite) => LoadModel(suite, IntegrationOf(suite));

    /// <summary>Loads the suite's model with an explicit integration override.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="integration">The integration for every integral defuzzifier, or <c>null</c> for the model's own.</param>
    /// <returns>The system.</returns>
    public FuzzySystem LoadModel(GoldenSuite suite, Integration? integration)
    {
        var path = Path.Combine(Root, suite.ModelPath.Replace('/', Path.DirectorySeparatorChar));
        var text = File.ReadAllText(path);
        var system = suite.ModelFormat switch
        {
            "fll" => FllFormat.Read(text, new FllReadOptions { Integration = integration }),
            "fis" => FisFormat.Read(text, new FisReadOptions { Integration = integration }),
            _ => throw new InvalidDataException($"{suite.Name}: unknown model format '{suite.ModelFormat}'."),
        };

        if (integration is null)
        {
            CheckPerOutputResolutions(suite, system);
        }

        return system;
    }

    /// <summary>When the suite records per-output resolutions, the model's resolutions must be exactly those.</summary>
    private static void CheckPerOutputResolutions(GoldenSuite suite, FuzzySystem system)
    {
        foreach (var (name, resolution) in suite.PerOutputResolution)
        {
            var actual = system.Outputs[name].Defuzzifier.Integration;
            if (actual is null || actual.Kind != Lotfi.IntegrationKind.Midpoint || actual.Resolution != resolution)
            {
                throw new InvalidDataException($"{suite.Name}: output '{name}' should integrate with Midpoint({resolution}), but the model gives {actual}.");
            }
        }
    }
}
