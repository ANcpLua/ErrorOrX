using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace ErrorOr.Analyzers;

/// <summary>
///     Reports EOE037: a read of the union property <c>ErrorOr&lt;T&gt;.Value</c> outside a pattern.
/// </summary>
/// <remarks>
///     Not reported:
///     <list type="bullet">
///         <item>a property pattern over the union, <c>result is { Value: Failure failure }</c>;</item>
///         <item>
///             <c>Value</c> as the input of a pattern, <c>result.Value is Success&lt;T&gt; s</c>, <c>result.Value switch</c>
///             or <c>switch (result.Value)</c>, which already tests for the case;
///         </item>
///         <item>implicit (compiler-generated) operations, generated code and <c>nameof</c>;</item>
///         <item>members of <c>ErrorOr&lt;T&gt;</c> itself, where <c>Value</c> means the case by design;</item>
///         <item>a <c>Value</c> that is not the union's <c>object</c> case property (6.x <c>ErrorOr&lt;T&gt;</c>).</item>
///     </list>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ErrorOrValueAccessAnalyzer : DiagnosticAnalyzer
{
    private const string ErrorOrMetadataName = "ErrorOr.ErrorOr`1";

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [UnionDescriptors.UnionValueRead];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(ErrorOrMetadataName) is not { } errorOr) return;

            start.RegisterOperationAction(ctx => AnalyzePropertyReference(ctx, errorOr), OperationKind.PropertyReference);
        });
    }

    private static void AnalyzePropertyReference(OperationAnalysisContext context, INamedTypeSymbol errorOr)
    {
        var reference = (IPropertyReferenceOperation)context.Operation;
        var property = reference.Property;

        if (property.IsStatic || !string.Equals(property.Name, "Value", StringComparison.Ordinal)) return;
        if (!SymbolEqualityComparer.Default.Equals(property.ContainingType.OriginalDefinition, errorOr)) return;

        // The union's Value is object?; in 6.x ErrorOr<T>.Value was the typed success value and reading it was right.
        if (property.Type.SpecialType != SpecialType.System_Object) return;

        if (reference.IsImplicit || IsPatternUse(reference) || IsInNameOf(reference) ||
            IsInsideType(context.ContainingSymbol, errorOr))
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            UnionDescriptors.UnionValueRead,
            NameLocation(reference.Syntax),
            property.ContainingType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
    }

    /// <summary>
    ///     True for <c>{ Value: ... }</c> property patterns and for <c>Value</c> as the tested input of
    ///     <c>is</c>, a switch expression or a switch statement.
    /// </summary>
    private static bool IsPatternUse(IOperation reference)
    {
        var current = reference;
        while ((current.Parent is IConversionOperation conversion && conversion.Operand == current) ||
               (current.Parent is IConditionalAccessOperation conditional && conditional.WhenNotNull == current))
        {
            current = current.Parent;
        }

        return current.Parent switch
        {
            IPropertySubpatternOperation subpattern => subpattern.Member == current,
            IIsPatternOperation isPattern => isPattern.Value == current,
            IIsTypeOperation isType => isType.ValueOperand == current,
            ISwitchExpressionOperation switchExpression => switchExpression.Value == current,
            ISwitchOperation switchStatement => switchStatement.Value == current,
            _ => false
        };
    }

    private static bool IsInNameOf(IOperation reference)
    {
        for (var current = reference.Parent; current is not null; current = current.Parent)
        {
            if (current is INameOfOperation) return true;
        }

        return false;
    }

    private static bool IsInsideType(ISymbol? symbol, INamedTypeSymbol type)
    {
        for (var containing = symbol?.ContainingType; containing is not null; containing = containing.ContainingType)
        {
            if (SymbolEqualityComparer.Default.Equals(containing.OriginalDefinition, type)) return true;
        }

        return false;
    }

    private static Location NameLocation(SyntaxNode syntax)
    {
        return syntax switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name.GetLocation(),
            MemberBindingExpressionSyntax memberBinding => memberBinding.Name.GetLocation(),
            _ => syntax.GetLocation()
        };
    }
}
