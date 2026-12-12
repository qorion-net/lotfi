using System;
using System.IO;
using System.Text;
using Lotfi.Internal;
using Lotfi.IO;

namespace Lotfi;

// Shortcuts for reading and writing model files (FllFormat, FisFormat).
public sealed partial class FuzzySystem
{
    /// <summary>Reads a system from FuzzyLite Language text (see <see cref="FllFormat"/>).</summary>
    /// <param name="text">The content of an <c>.fll</c> file.</param>
    /// <param name="options">Reading options; <c>null</c> for the defaults.</param>
    /// <returns>The system.</returns>
    /// <exception cref="FuzzyFormatException">The text is invalid or uses an unsupported feature.</exception>
    public static FuzzySystem FromFll(string text, FllReadOptions? options = null) => FllFormat.Read(text, options);

    /// <summary>Reads a system from MATLAB <c>.fis</c> text (see <see cref="FisFormat"/>).</summary>
    /// <param name="text">The content of a <c>.fis</c> file.</param>
    /// <param name="options">Reading options; <c>null</c> for the defaults.</param>
    /// <returns>The system.</returns>
    /// <exception cref="FuzzyFormatException">The text is invalid or uses an unsupported feature.</exception>
    public static FuzzySystem FromFis(string text, FisReadOptions? options = null) => FisFormat.Read(text, options);

    /// <summary>Reads a <c>.fll</c> or <c>.fis</c> file (chosen by the extension, in any case) with the default options.</summary>
    /// <param name="path">The file path.</param>
    /// <returns>The system.</returns>
    /// <remarks>The file is read with <see cref="File.ReadAllText(string)"/>, whose exceptions pass through unchanged.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">The extension is neither <c>.fll</c> nor <c>.fis</c>, or the path is empty or invalid.</exception>
    /// <exception cref="FuzzyFormatException">The file is invalid; the message starts with the path.</exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">A directory of the path does not exist.</exception>
    /// <exception cref="PathTooLongException">The path is longer than the system allows.</exception>
    /// <exception cref="IOException">Another I/O error occurred while reading (for example the file is locked).</exception>
    /// <exception cref="UnauthorizedAccessException">The path is a directory, or reading the file is not permitted.</exception>
    /// <exception cref="NotSupportedException">The path has an invalid format (on runtimes that check it, such as Mono).</exception>
    public static FuzzySystem Load(string path)
    {
        var isFll = IsFll(path);
        var text = File.ReadAllText(path);
        try
        {
            return isFll ? FllFormat.Read(text) : FisFormat.Read(text);
        }
        catch (FuzzyFormatException exception)
        {
            throw new FuzzyFormatException($"{path}: {exception.Message}", exception.Line, exception);
        }
    }

    /// <summary>Writes the system as FuzzyLite Language text (see <see cref="FllFormat"/>).</summary>
    /// <param name="options">Writing options; <c>null</c> for the defaults.</param>
    /// <returns>The <c>.fll</c> text.</returns>
    /// <exception cref="FuzzyFormatException">The system uses a custom membership function, operator or hedge.</exception>
    public string ToFll(FllWriteOptions? options = null) => FllFormat.Write(this, options);

    /// <summary>Writes the system as MATLAB <c>.fis</c> text (see <see cref="FisFormat"/>).</summary>
    /// <param name="options">Writing options; <c>null</c> for the defaults.</param>
    /// <returns>The <c>.fis</c> text.</returns>
    /// <remarks>
    /// A <c>.fis</c> rule stores one term index per input, not the order of the propositions: they are read back in
    /// input order. A rule written in another order is combined in another order after reading, which for
    /// non-idempotent operators (e.g. AlgebraicProduct with three or more propositions) can change results in the last
    /// few ulp; rules in input order evaluate identically.
    /// </remarks>
    /// <exception cref="FuzzyFormatException">The system uses something the format cannot express.</exception>
    public string ToFis(FisWriteOptions? options = null) => FisFormat.Write(this, options);

    /// <summary>Writes the system to a <c>.fll</c> or <c>.fis</c> file (chosen by the extension) as UTF-8 without a byte-order mark.</summary>
    /// <param name="path">The file path; an existing file is replaced.</param>
    /// <remarks>
    /// The text is produced first (so a <see cref="FuzzyFormatException"/> leaves the file untouched) and written with
    /// <see cref="File.WriteAllText(string, string, Encoding)"/>, whose exceptions pass through unchanged.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">The extension is neither <c>.fll</c> nor <c>.fis</c>, or the path is empty or invalid.</exception>
    /// <exception cref="FuzzyFormatException">The system cannot be expressed in the format.</exception>
    /// <exception cref="DirectoryNotFoundException">A directory of the path does not exist.</exception>
    /// <exception cref="PathTooLongException">The path is longer than the system allows.</exception>
    /// <exception cref="IOException">Another I/O error occurred while writing (for example the file is locked).</exception>
    /// <exception cref="UnauthorizedAccessException">The path is a directory or a read-only file, or writing is not permitted.</exception>
    /// <exception cref="NotSupportedException">The path has an invalid format (on runtimes that check it, such as Mono).</exception>
    public void Save(string path)
    {
        var text = IsFll(path) ? ToFll() : ToFis();
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static bool IsFll(string path)
    {
        var extension = Path.GetExtension(Guard.NotNull(path));
        if (string.Equals(extension, ".fll", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(extension, ".fis", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        throw new ArgumentException($"Cannot tell the model format from the extension of '{path}'; use .fll (FuzzyLite) or .fis (MATLAB), or call FllFormat/FisFormat directly.", nameof(path));
    }
}
