using System;

namespace Lotfi;

/// <summary>
/// Thrown when a model file (<c>.fll</c>, <c>.fis</c>) cannot be read, with <see cref="Line"/> locating the problem, or
/// when a system uses something the target format cannot represent (<see cref="Line"/> is 0 then).
/// </summary>
public class FuzzyFormatException : FuzzyException
{
    /// <summary>Creates an exception with a default message.</summary>
    public FuzzyFormatException()
        : base("The fuzzy model file is invalid.")
    {
    }

    /// <summary>Creates an exception with the given message.</summary>
    /// <param name="message">A description of the problem.</param>
    public FuzzyFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with the given message and cause.</summary>
    /// <param name="message">A description of the problem.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public FuzzyFormatException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates an exception for a problem on a specific line of the file.</summary>
    /// <param name="message">A description of the problem.</param>
    /// <param name="line">The 1-based line number in the file.</param>
    /// <param name="innerException">The exception that caused this one, if any.</param>
    public FuzzyFormatException(string message, int line, Exception? innerException = null)
        : base(message, innerException)
    {
        Line = line;
    }

    /// <summary>The 1-based line number of the problem, or 0 when it does not belong to a single line.</summary>
    public int Line { get; }
}
