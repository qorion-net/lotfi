using System;
using System.Collections.Generic;
using System.Linq;

namespace Lotfi.IO;

/// <summary>Lookup of the built-in operators and hedges by name, and checks that an object is one of them.</summary>
internal static class BuiltIns
{
    /// <summary>The built-in T-norm with this FuzzyLite class name (any case), or <c>null</c>.</summary>
    public static TNorm? FindTNorm(string name) =>
        TNorm.BuiltIn.FirstOrDefault(n => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The built-in S-norm with this FuzzyLite class name (any case), or <c>null</c>.</summary>
    public static SNorm? FindSNorm(string name) =>
        SNorm.BuiltIn.FirstOrDefault(n => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase));

    public static IEnumerable<string> TNormNames => TNorm.BuiltIn.Select(n => n.Name);

    public static IEnumerable<string> SNormNames => SNorm.BuiltIn.Select(n => n.Name);

    public static bool IsBuiltIn(TNorm norm) => TNorm.TryFromName(norm.Name, out var builtIn) && ReferenceEquals(builtIn, norm);

    public static bool IsBuiltIn(SNorm norm) => SNorm.TryFromName(norm.Name, out var builtIn) && ReferenceEquals(builtIn, norm);

    public static bool IsBuiltIn(Hedge hedge) => Hedge.TryFromName(hedge.Name, out var builtIn) && ReferenceEquals(builtIn, hedge);

    /// <summary>Throws unless the T-norm is built in (custom operators are code, which no file format can hold).</summary>
    public static void RequireBuiltIn(TNorm norm, string role, string format)
    {
        if (!IsBuiltIn(norm))
        {
            throw ModelText.Error($"The {role} '{norm.Name}' is a custom T-norm, which cannot be written to {format}; use a built-in operator.");
        }
    }

    /// <summary>Throws unless the S-norm is built in.</summary>
    public static void RequireBuiltIn(SNorm norm, string role, string format)
    {
        if (!IsBuiltIn(norm))
        {
            throw ModelText.Error($"The {role} '{norm.Name}' is a custom S-norm, which cannot be written to {format}; use a built-in operator.");
        }
    }
}
