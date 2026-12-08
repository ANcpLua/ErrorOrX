using Microsoft.CodeAnalysis;

namespace ErrorOr.Analyzers;

/// <summary>
///     Diagnostic descriptors for <c>ErrorOr&lt;T&gt;</c> runtime usage, shipped inside the <c>ErrorOrX</c> package so
///     both runtime-only consumers and <c>ErrorOrX.Generators</c> consumers receive them without duplicate registration.
/// </summary>
public static class UnionDescriptors
{
    private const string UsageCategory = "ErrorOr.Usage";

    /// <summary>
    ///     EOE037 — a read of <c>ErrorOr&lt;T&gt;.Value</c> outside a pattern. Since 7.0.0 <c>ErrorOr&lt;T&gt;</c> is a
    ///     C# 15 union whose compiler-generated <c>object? Value</c> is the case it holds (<c>Success&lt;T&gt;</c> or
    ///     <c>Failure</c>); the success value is <c>SuccessValue</c>. Code written for 6.x, where <c>Value</c> was the
    ///     typed value, still compiles wherever <c>object</c> is accepted (logging, string interpolation, JSON,
    ///     assertions) and then hands over the case record instead of the value.
    /// </summary>
    public static readonly DiagnosticDescriptor UnionValueRead = new(
        "EOE037",
        "ErrorOr<T>.Value is the union's case, not the success value",
        "'{0}.Value' is the case the union holds (Success<T> or Failure) as object, not the success value. " +
        "Use SuccessValue for the value, or switch over Success<T> and Failure.",
        UsageCategory,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "ErrorOr<T> is a C# 15 union since 7.0.0. Its compiler-generated Value property returns the case " +
                     "(Success<T> or Failure) typed as object, while 6.x returned the success value. A read that 6.x code " +
                     "relied on still compiles where object is accepted and then passes the case record on. Patterns over " +
                     "the union and the union's own members are not reported.",
        helpLinkUri: "https://github.com/ANcpLua/ErrorOrX#matching-errorort-700");
}
