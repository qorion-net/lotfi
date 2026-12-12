using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Lotfi.IO;

/// <summary>Text helpers shared by the <c>.fll</c> and <c>.fis</c> readers and writers (culture-invariant throughout).</summary>
internal static class ModelText
{
    /// <summary>Splits text into lines, tolerating a byte-order mark and LF, CRLF or CR line ends.</summary>
    public static string[] Lines(string text)
    {
        if (text.Length > 0 && text[0] == '﻿')
        {
            text = text.Substring(1);
        }

        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
    }

    /// <summary>Splits on whitespace, dropping empty entries.</summary>
    public static string[] Words(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Parses an invariant decimal or scientific number, or one of the tokens <c>nan</c>, <c>inf</c>, <c>+inf</c>,
    /// <c>-inf</c>, <c>infinity</c> (any case). Thousands separators and decimal commas are rejected.
    /// </summary>
    public static bool TryParseNumber(string token, out double value)
    {
        var text = token.Trim();
        switch (text.ToLowerInvariant())
        {
            case "nan":
            case "+nan":
            case "-nan":
                value = double.NaN;
                return true;
            case "inf":
            case "+inf":
            case "infinity":
            case "+infinity":
                value = double.PositiveInfinity;
                return true;
            case "-inf":
            case "-infinity":
                value = double.NegativeInfinity;
                return true;
        }

        // Overflowing literals such as 1e400 become infinities, as in C++ strtod and Python float().
        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
        return double.TryParse(text, style, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Parses <c>true</c> or <c>false</c> (any case).</summary>
    public static bool TryParseBoolean(string token, out bool value)
    {
        value = string.Equals(token, "true", StringComparison.OrdinalIgnoreCase);
        return value || string.Equals(token, "false", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Shortest round-trippable invariant representation; <c>nan</c>, <c>inf</c> and <c>-inf</c> for non-finite values.</summary>
    public static string Number(double value)
    {
        if (double.IsNaN(value))
        {
            return "nan";
        }

        if (double.IsInfinity(value))
        {
            return value > 0 ? "inf" : "-inf";
        }

        // "R" round-trips on .NET Core 3.0+, but not on every runtime that consumes the netstandard2.1 build.
        return Internal.Format.RoundTrip(value);
    }

    /// <summary>An integer in invariant format (negative signs are always ASCII '-').</summary>
    public static string Integer(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>A format error located on a line of the file.</summary>
    public static FuzzyFormatException Error(int line, string message, Exception? innerException = null) =>
        new($"Line {Integer(line)}: {message}", line, innerException);

    /// <summary>A format error not tied to one line (also used for systems that cannot be written).</summary>
    public static FuzzyFormatException Error(string message, Exception? innerException = null) =>
        new(message, innerException);

    /// <summary>The message of an exception raised while building the model, without the runtime's parameter suffix.</summary>
    public static string Describe(Exception exception) =>
        exception is ArgumentException argument ? Internal.Messages.WithoutParameterName(argument) : exception.Message;

    /// <summary>Joins names for messages: <c>'a', 'b' or 'c'</c>.</summary>
    public static string Alternatives(IEnumerable<string> names)
    {
        var list = new List<string>(names);
        var text = new StringBuilder();
        for (var i = 0; i < list.Count; i++)
        {
            if (i > 0)
            {
                text.Append(i == list.Count - 1 ? " or " : ", ");
            }

            text.Append('\'').Append(list[i]).Append('\'');
        }

        return text.ToString();
    }
}
