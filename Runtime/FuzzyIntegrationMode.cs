namespace Lotfi.Unity
{
    /// <summary>How the Mamdani outputs of a model read from text are defuzzified.</summary>
    public enum FuzzyIntegrationMode
    {
        /// <summary>
        /// As the file says: the source tool's sampling (FuzzyLite midpoint, MATLAB Riemann), unless the file carries a
        /// <c>lotfi: integration</c> directive.
        /// </summary>
        AsWritten = 0,

        /// <summary>Exact whenever the output is exactly integrable, otherwise a fine piecewise-linear approximation.</summary>
        Auto = 1,

        /// <summary>Exact integration only; compiling fails if an output cannot be integrated exactly.</summary>
        Exact = 2,
    }
}
