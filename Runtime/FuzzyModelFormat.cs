namespace Lotfi.Unity
{
    /// <summary>The text format of a fuzzy model.</summary>
    public enum FuzzyModelFormat
    {
        /// <summary>FuzzyLite Language (<c>.fll</c>), read with <see cref="Lotfi.IO.FllFormat"/>.</summary>
        Fll = 0,

        /// <summary>MATLAB Fuzzy Logic Toolbox (<c>.fis</c>), read with <see cref="Lotfi.IO.FisFormat"/>.</summary>
        Fis = 1,
    }
}
