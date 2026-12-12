using System;

namespace Lotfi.Internal;

/// <summary>Helpers for composing exception messages.</summary>
internal static class Messages
{
    /// <summary>
    /// The first line of an argument exception's message without the runtime-specific parameter-name suffix, so it
    /// can be embedded in a definition error.
    /// </summary>
    public static string WithoutParameterName(ArgumentException exception)
    {
        var message = exception.Message;
        var newline = message.IndexOfAny(['\r', '\n']);
        if (newline >= 0)
        {
            message = message.Substring(0, newline);
        }

        var suffix = $" (Parameter '{exception.ParamName}')";
        return message.EndsWith(suffix, StringComparison.Ordinal) ? message.Substring(0, message.Length - suffix.Length) : message;
    }
}
