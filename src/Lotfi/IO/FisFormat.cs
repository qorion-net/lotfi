using Lotfi.Internal;

namespace Lotfi.IO;

/// <summary>
/// Reads and writes the MATLAB Fuzzy Logic Toolbox text format (<c>.fis</c>) for Mamdani and Sugeno systems.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading</b> follows the conventions of MATLAB's <c>evalfis</c> by default (verified against MATLAB R2026b with
/// Fuzzy Logic Toolbox 26.2 and against GNU Octave's fuzzy-logic-toolkit 0.6.2): Mamdani outputs are integrated with
/// <see cref="Integration.Riemann(int)"/> over 101 points (the <c>evalfis</c> default), an input outside its range is
/// used as given (<see cref="OutOfRangePolicy.Allow"/>) and an output returns the midpoint of its range when no rule
/// fires. Files written by MATLAB's <c>writeFIS</c> read as they are. All built-in membership functions are supported
/// with MATLAB's parameter order (<c>trimf trapmf gaussmf gauss2mf gbellmf sigmf dsigmf psigmf zmf smf pimf linzmf
/// linsmf constant linear</c>), as are the operator names of MATLAB
/// (<c>min prod max probor sum</c>) and those written by FuzzyLite and Octave (<c>algebraic_product</c>,
/// <c>bounded_difference</c>, <c>einstein_sum</c>, ...). Rule lines use 1-based term indices, 0 for "don't care", a
/// negative index for <c>not</c>, a weight and the connective (1 = and, 2 = or); propositions are joined in input order.
/// Names that are not identifiers of the rule language (<c>'service quality'</c>) are sanitized
/// (<c>service_quality</c>), and the original is kept as <see cref="Variable.DisplayName"/> /
/// <see cref="Term.DisplayName"/>, which <see cref="Write"/> writes back.
/// </para>
/// <para>
/// Unsupported constructs raise <see cref="FuzzyFormatException"/> naming the line: type-2 systems (a
/// <c>TypeReductionMethod</c> key or a lower membership function after the parameters), custom MATLAB
/// functions (membership, operator or defuzzification methods), negated consequents, fractional rule indices (hedge
/// encodings), non-finite parameters, and <c>smf</c>/<c>pimf</c>/<c>linsmf</c>/<c>linzmf</c> with a ≥ b and
/// <c>zmf</c> with a &gt; b (MATLAB turns those into steps that differ from the FuzzyLite shapes).
/// </para>
/// <para>
/// <b>Writing</b> needs a system that MATLAB can express; otherwise <see cref="FuzzyFormatException"/> names the
/// obstacle: Tsukamoto systems, terms without a MATLAB counterpart (Rectangle, Cosine, Concave, Spike, Binary, Discrete,
/// custom functions), heights other than 1, infinite parameters, hedges other than <c>not</c>, antecedents mixing
/// <c>and</c> and <c>or</c> or using an input twice, outputs with different aggregations or defuzzification methods, and
/// custom operators. Ramp is written as <c>linsmf</c>/<c>linzmf</c>. Operators without a MATLAB built-in (built-in
/// are <c>min prod max probor sum</c>) are written with the Octave toolkit's names, such as
/// <c>bounded_difference</c>; MATLAB's <c>readfis</c> needs functions of those names on its path. Settings that the
/// format cannot store (an integration other than Riemann(101), a default value other than the range midpoint, output
/// clamping, an input out-of-range policy other than Allow) are kept as directives in <c>%</c> comment lines, such as
/// <c>% lotfi: default nan</c>, which Lotfi reads back, so that reading a written system evaluates identically to the
/// original — with one exception: a <c>.fis</c> rule cannot store the order of its propositions (it holds one term
/// index per input), so they are read back in input order, and a rule written in another order may then differ in the
/// last few ulp for operators that are not idempotent (e.g. AlgebraicProduct over three or more propositions). Other
/// tools see comments and apply their own behaviour for those settings (MATLAB's <c>readfis</c> ignores them without a
/// warning).
/// </para>
/// </remarks>
public static class FisFormat
{
    /// <summary>Reads a system from MATLAB <c>.fis</c> text.</summary>
    /// <param name="text">The content of a <c>.fis</c> file (a byte-order mark and any line ending are accepted).</param>
    /// <param name="options">Reading options; <c>null</c> for the defaults.</param>
    /// <returns>The system.</returns>
    /// <exception cref="FuzzyFormatException">The text is invalid or uses an unsupported feature; <see cref="FuzzyFormatException.Line"/> locates it.</exception>
    public static FuzzySystem Read(string text, FisReadOptions? options = null) =>
        FisReader.Read(Guard.NotNull(text), options ?? new FisReadOptions());

    /// <summary>Writes a system as MATLAB <c>.fis</c> text.</summary>
    /// <param name="system">A Mamdani or Sugeno system.</param>
    /// <param name="options">Writing options; <c>null</c> for the defaults.</param>
    /// <returns>The <c>.fis</c> text.</returns>
    /// <remarks>
    /// The format cannot store the order of a rule's propositions: they are written (and read back) in input order. A
    /// rule written in another order is combined in another order after reading, which for non-idempotent operators
    /// can change results in the last few ulp; rules whose propositions are in input order evaluate identically.
    /// </remarks>
    /// <exception cref="FuzzyFormatException">The system uses something the format cannot express (the message names it).</exception>
    public static string Write(FuzzySystem system, FisWriteOptions? options = null) =>
        FisWriter.Write(Guard.NotNull(system), options ?? new FisWriteOptions());
}
