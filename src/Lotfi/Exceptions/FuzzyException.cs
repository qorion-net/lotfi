using System;

namespace Lotfi;

/// <summary>Base class of every exception that Lotfi raises for an invalid fuzzy model or model file.</summary>
/// <remarks>
/// Invalid call arguments (an unknown input name, a span of the wrong length, …) are reported with the standard
/// <see cref="ArgumentException"/> family instead.
/// </remarks>
public class FuzzyException : Exception
{
    /// <summary>Creates an exception with a default message.</summary>
    public FuzzyException()
        : base("A fuzzy logic error occurred.")
    {
    }

    /// <summary>Creates an exception with the given message.</summary>
    /// <param name="message">A description of the error.</param>
    public FuzzyException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with the given message and cause.</summary>
    /// <param name="message">A description of the error.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public FuzzyException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
