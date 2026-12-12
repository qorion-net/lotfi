using System;

namespace Lotfi;

/// <summary>
/// Thrown by the builders and by <see cref="FuzzySystemBuilder.Build"/> when a fuzzy model is invalid: bad names or
/// ranges, invalid membership-function parameters, unresolved rule references, incompatible operators, …
/// The message always names the offending variable, term or rule.
/// </summary>
public class FuzzyDefinitionException : FuzzyException
{
    /// <summary>Creates an exception with a default message.</summary>
    public FuzzyDefinitionException()
        : base("The fuzzy model is invalid.")
    {
    }

    /// <summary>Creates an exception with the given message.</summary>
    /// <param name="message">A description of the problem, naming the offending element.</param>
    public FuzzyDefinitionException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with the given message and cause.</summary>
    /// <param name="message">A description of the problem, naming the offending element.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public FuzzyDefinitionException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
