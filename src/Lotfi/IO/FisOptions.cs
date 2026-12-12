namespace Lotfi.IO;

/// <summary>Options for <see cref="FisFormat.Read"/>.</summary>
public sealed class FisReadOptions
{
    /// <summary>
    /// Replaces the integration of the Mamdani outputs, for example <see cref="Lotfi.Integration.Auto"/> to get exact
    /// results from an imported model. <c>null</c> (the default) follows MATLAB's <c>evalfis</c>:
    /// <see cref="Lotfi.Integration.Riemann(int)"/> with 101 points (unless a Lotfi directive in the file says
    /// otherwise).
    /// </summary>
    public Integration? Integration { get; init; }
}

/// <summary>Options for <see cref="FisFormat.Write"/>.</summary>
public sealed class FisWriteOptions
{
    private readonly string _newLine = "\n";

    /// <summary>The line ending: <c>"\n"</c> (default) or <c>"\r\n"</c>.</summary>
    /// <exception cref="System.ArgumentException">The value is another string.</exception>
    public string NewLine
    {
        get => _newLine;
        init => _newLine = LineEnding.Check(value, nameof(NewLine));
    }
}
