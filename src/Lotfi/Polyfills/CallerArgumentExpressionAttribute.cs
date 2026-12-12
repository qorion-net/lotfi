#if NETSTANDARD2_1
namespace System.Runtime.CompilerServices;

/// <summary>Compiler support attribute that captures the source text of an argument (netstandard2.1 polyfill).</summary>
[AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = false)]
internal sealed class CallerArgumentExpressionAttribute : Attribute
{
    /// <summary>Creates the attribute for the parameter named <paramref name="parameterName"/>.</summary>
    public CallerArgumentExpressionAttribute(string parameterName) => ParameterName = parameterName;

    /// <summary>The name of the parameter whose argument expression is captured.</summary>
    public string ParameterName { get; }
}
#endif
