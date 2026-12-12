using Lotfi.Internal;

namespace Lotfi.IO;

/// <summary>
/// Reads and writes the FuzzyLite Language (<c>.fll</c>) of FuzzyLite 6, the interchange format of Lotfi's term,
/// operator and hedge definitions.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading</b> reproduces FuzzyLite's numbers by default: <c>defuzzifier: Centroid 100</c> becomes
/// <see cref="Integration.Midpoint(int)"/> with 100 samples, <c>lock-range</c> on an input becomes
/// <see cref="OutOfRangePolicy.Clamp"/> (otherwise <see cref="OutOfRangePolicy.Allow"/>), on an output
/// <see cref="OutputVariableBuilder.ClampToRange"/>, and a missing <c>default:</c> is NaN as in FuzzyLite. The system
/// kind is inferred: an integral defuzzifier makes a Mamdani system, a weighted defuzzifier with Constant/Linear terms a
/// Takagi-Sugeno system and one with monotonic terms a Tsukamoto system; mixing kinds is an error. FuzzyLite 5 keys
/// (<c>accumulation</c>, a T-norm in <c>activation</c>, <c>lock-valid</c>) are accepted, <c>description</c> lines are
/// ignored, disabled rule blocks are skipped, and several rule blocks are merged when the operators their rules use agree.
/// Keys, type and operator names match in any case; variable and term names are case-sensitive.
/// </para>
/// <para>
/// Anything that Lotfi cannot evaluate exactly as FuzzyLite would raises <see cref="FuzzyFormatException"/> naming the
/// line: activation methods other than General, <c>lock-previous: true</c>, <c>Function</c> terms (and pyfuzzylite's
/// <c>Arc</c>/<c>SemiEllipse</c>), hedges in consequents, the <c>any</c> hedge, disabled variables, missing
/// Mamdani operators (<c>implication: none</c>, <c>aggregation: none</c>) and rule weights outside [0, 1].
/// </para>
/// <para>
/// <b>Writing</b> produces FuzzyLite 6 layout with shortest round-trip numbers. Settings that FuzzyLite cannot express
/// (an integration other than <see cref="IntegrationKind.Midpoint"/>, <see cref="OutOfRangePolicy.Throw"/>) are kept as
/// directives in <c>#</c> comment lines, such as <c># lotfi: integration Auto</c>, which Lotfi reads back, so that
/// reading a written system evaluates identically to the original; FuzzyLite sees comments (it then integrates with the
/// written resolution). Custom membership functions, operators and hedges cannot be written
/// (<see cref="FuzzyFormatException"/>), nor a rule that uses a term named <c>any</c> (a FuzzyLite hedge), nor a system
/// name that would not read back unchanged (one containing <c>#</c> or a line break, or with leading or trailing
/// whitespace). Display names are not written; variable and term names are identifiers, which are always safe.
/// </para>
/// </remarks>
public static class FllFormat
{
    /// <summary>Reads a system from FuzzyLite Language text.</summary>
    /// <param name="text">The content of an <c>.fll</c> file (a byte-order mark and any line ending are accepted).</param>
    /// <param name="options">Reading options; <c>null</c> for the defaults.</param>
    /// <returns>The system.</returns>
    /// <exception cref="FuzzyFormatException">The text is invalid or uses an unsupported feature; <see cref="FuzzyFormatException.Line"/> locates it.</exception>
    public static FuzzySystem Read(string text, FllReadOptions? options = null) =>
        FllReader.Read(Guard.NotNull(text), options ?? new FllReadOptions());

    /// <summary>Writes a system as FuzzyLite Language text.</summary>
    /// <param name="system">The system.</param>
    /// <param name="options">Writing options; <c>null</c> for the defaults.</param>
    /// <returns>The <c>.fll</c> text.</returns>
    /// <exception cref="FuzzyFormatException">The system uses a custom membership function, operator or hedge, or its name cannot be written (see the remarks).</exception>
    public static string Write(FuzzySystem system, FllWriteOptions? options = null) =>
        FllWriter.Write(Guard.NotNull(system), options ?? new FllWriteOptions());
}
