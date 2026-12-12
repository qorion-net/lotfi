using System;

namespace Lotfi;

/// <summary>
/// Thrown when a rule written in the rule language cannot be parsed or refers to an unknown variable, term or hedge.
/// The message points at the offending text, for example:
/// <code>
/// Rule 2, column 15: unknown term 'excelent' for variable 'service'. Did you mean 'excellent'?
///     if service is excelent then tip is generous
///                   ^^^^^^^^
/// </code>
/// </summary>
public class RuleSyntaxException : FuzzyDefinitionException
{
    /// <summary>Creates an exception with a default message.</summary>
    public RuleSyntaxException()
        : base("The rule is invalid.")
    {
        RuleText = string.Empty;
    }

    /// <summary>Creates an exception with the given message.</summary>
    /// <param name="message">A description of the problem.</param>
    public RuleSyntaxException(string message)
        : base(message)
    {
        RuleText = string.Empty;
    }

    /// <summary>Creates an exception with the given message and cause.</summary>
    /// <param name="message">A description of the problem.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public RuleSyntaxException(string message, Exception? innerException)
        : base(message, innerException)
    {
        RuleText = string.Empty;
    }

    /// <summary>Creates an exception that locates the problem inside the rule text.</summary>
    /// <param name="message">The complete message, including the location and the caret display.</param>
    /// <param name="ruleText">The text of the offending rule.</param>
    /// <param name="line">The 1-based line of the problem in the text passed to the builder.</param>
    /// <param name="column">The 1-based column of the problem within that line.</param>
    /// <param name="suggestion">The closest known name, when the problem is an unknown name.</param>
    public RuleSyntaxException(string message, string ruleText, int line, int column, string? suggestion)
        : base(message)
    {
        RuleText = ruleText ?? string.Empty;
        Line = line;
        Column = column;
        Suggestion = suggestion;
    }

    /// <summary>The 1-based line of the problem in the text passed to <c>Rule</c>/<c>Rules</c>.</summary>
    public int Line { get; }

    /// <summary>The 1-based column of the problem within <see cref="Line"/>.</summary>
    public int Column { get; }

    /// <summary>The text of the offending rule.</summary>
    public string RuleText { get; }

    /// <summary>The closest known name ("did you mean …?") for an unknown variable, term or hedge; otherwise <c>null</c>.</summary>
    public string? Suggestion { get; }
}
