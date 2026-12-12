using System;

namespace Lotfi.IO;

/// <summary>Options for <see cref="FllFormat.Read"/>.</summary>
public sealed class FllReadOptions
{
    private readonly int _defaultResolution = 1000;

    /// <summary>
    /// Replaces the integration of every integral defuzzifier, for example <see cref="Lotfi.Integration.Auto"/> to get
    /// exact results from an imported model. <c>null</c> (the default) reproduces FuzzyLite: <c>Centroid 100</c> means
    /// <see cref="Lotfi.Integration.Midpoint(int)"/> with 100 samples (unless a Lotfi directive in the file says otherwise).
    /// </summary>
    public Integration? Integration { get; init; }

    /// <summary>
    /// The number of samples for an integral defuzzifier written without a resolution (e.g. <c>defuzzifier: Centroid</c>).
    /// Default 1000, the default resolution of pyfuzzylite 8; other FuzzyLite versions may use another default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside [<see cref="Integration.MinResolution"/>, <see cref="Integration.MaxResolution"/>].</exception>
    public int DefaultResolution
    {
        get => _defaultResolution;
        init => _defaultResolution = Lotfi.Integration.IsValidResolution(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(DefaultResolution), value, $"The default resolution must be from {Lotfi.Integration.MinResolution} to {Lotfi.Integration.MaxResolution}.");
    }
}

/// <summary>Options for <see cref="FllFormat.Write"/>.</summary>
public sealed class FllWriteOptions
{
    private readonly string _indent = "  ";
    private readonly string _newLine = "\n";

    /// <summary>The indentation of the lines inside a section: spaces or tabs (default two spaces, as FuzzyLite writes).</summary>
    /// <exception cref="ArgumentException">The value contains other characters.</exception>
    public string Indent
    {
        get => _indent;
        init => _indent = value is not null && value.Trim(' ', '\t').Length == 0
            ? value
            : throw new ArgumentException("The indentation must consist of spaces or tabs.", nameof(Indent));
    }

    /// <summary>The line ending: <c>"\n"</c> (default) or <c>"\r\n"</c>.</summary>
    /// <exception cref="ArgumentException">The value is another string.</exception>
    public string NewLine
    {
        get => _newLine;
        init => _newLine = LineEnding.Check(value, nameof(NewLine));
    }
}

/// <summary>Validates line endings for the write options.</summary>
internal static class LineEnding
{
    public static string Check(string value, string parameterName) =>
        value is "\n" or "\r\n" ? value : throw new ArgumentException("The line ending must be \"\\n\" or \"\\r\\n\".", parameterName);
}
