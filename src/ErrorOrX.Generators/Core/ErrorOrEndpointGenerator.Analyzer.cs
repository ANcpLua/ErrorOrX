using ErrorOr.Analyzers;
using ANcpLua.Roslyn.Utilities.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ErrorOr.Generators;

/// <summary>
///     Analyzer partial for OpenAPI and AOT validation (EOE022-EOE026).
/// </summary>
public sealed partial class ErrorOrEndpointGenerator
{
    /// <summary>
    ///     Collects all types that require JSON serialization from the endpoint descriptors.
    ///     Pure function — no diagnostics, just type collection.
    /// </summary>
    private static (Dictionary<string, TypeOrigin> BodyTypes, Dictionary<string, TypeOrigin> ResponseTypes)
        CollectSerializableTypes(ImmutableArray<EndpointDescriptor> endpoints)
    {
        var bodyTypes = new Dictionary<string, TypeOrigin>(); // typeFqn -> first endpoint needing it
        var responseTypes = new Dictionary<string, TypeOrigin>();

        foreach (var ep in endpoints)
        {
            foreach (var param in ep.EnumerateAllParameters())
            {
                if (param.Source != ParameterSource.Body) continue;

                var bodyTypeFqn = param.NonNullTypeFqn;
                if (!bodyTypes.ContainsKey(bodyTypeFqn))
                    bodyTypes[bodyTypeFqn] = new TypeOrigin(ep.HandlerMethodName, ep.HandlerLocation);
            }

            if (ep.Sse.IsSse)
            {
                if (ep.Sse.SseItemTypeFqn is { } sseItemFqn)
                {
                    var normalizedItem = sseItemFqn.TrimEnd('?');
                    if (!responseTypes.ContainsKey(normalizedItem))
                        responseTypes[normalizedItem] = new TypeOrigin(ep.HandlerMethodName, ep.HandlerLocation);
                }
            }
            else if (!string.IsNullOrEmpty(ep.SuccessTypeFqn))
            {
                var successInfo = ResultsUnionTypeBuilder.GetSuccessResponseInfo(
                    ep.SuccessTypeFqn,
                    ep.SuccessKind,
                    ep.IsAcceptedResponse);

                var normalizedSuccess = ep.SuccessTypeFqn.TrimEnd('?');
                if (successInfo.HasBody && !responseTypes.ContainsKey(normalizedSuccess))
                    responseTypes[normalizedSuccess] = new TypeOrigin(ep.HandlerMethodName, ep.HandlerLocation);
            }
        }

        // Always need ProblemDetails for error responses
        if (!responseTypes.ContainsKey(WellKnownTypes.Fqn.ProblemDetails))
            responseTypes[WellKnownTypes.Fqn.ProblemDetails] = new TypeOrigin("ErrorOr endpoints", default);
        if (!responseTypes.ContainsKey(WellKnownTypes.Fqn.HttpValidationProblemDetails))
            responseTypes[WellKnownTypes.Fqn.HttpValidationProblemDetails] = new TypeOrigin("ErrorOr endpoints", default);

        return (bodyTypes, responseTypes);
    }

    /// <summary>The first endpoint that introduced a serializable type, for diagnostic text and location.</summary>
    private readonly record struct TypeOrigin(string EndpointName, LocationInfo Location);

    private static void AnalyzeJsonContextCoverage(
        SourceProductionContext spc,
        ImmutableArray<EndpointDescriptor> endpoints,
        ImmutableArray<JsonContextInfo> userContexts,
        bool publishAot)
    {
        if (endpoints.IsDefaultOrEmpty) return;

        var (bodyTypes, responseTypes) = CollectSerializableTypes(endpoints);

        // CRITICAL: If no user-defined JsonSerializerContext exists but we have body parameters,
        // this is an ERROR in AOT mode. The generated ErrorOrJsonContext cannot be used by
        // System.Text.Json source generator because Roslyn generators cannot see output from
        // other generators.
        // Only emit EOE026 when PublishAot=true to avoid false positives in non-AOT builds.
        if (userContexts.IsDefaultOrEmpty)
        {
            if (publishAot)
            {
                foreach (var kvp in bodyTypes)
                {
                    if (kvp.Key.IsPrimitiveJsonType()) continue;

                    var displayType = kvp.Key.StripGlobalPrefix();
                    spc.ReportDiagnostic(Diagnostic.Create(
                        Descriptors.MissingJsonContextForBody,
                        kvp.Value.Location.ToLocationOrNone(),
                        kvp.Value.EndpointName,
                        displayType));
                }
            }

            return;
        }

        // User has a JsonSerializerContext - check if all needed types are registered
        var registeredTypes = new HashSet<string>();
        foreach (var ctx in userContexts)
        {
            foreach (var typeFqn in ctx.SerializableTypes)
                registeredTypes.Add(typeFqn);
        }

        // Combine all needed types
        var allNeededTypes = new Dictionary<string, TypeOrigin>();
        foreach (var kvp in bodyTypes)
        {
            if (!allNeededTypes.ContainsKey(kvp.Key))
                allNeededTypes[kvp.Key] = kvp.Value;
        }

        foreach (var kvp in responseTypes)
        {
            if (!allNeededTypes.ContainsKey(kvp.Key))
                allNeededTypes[kvp.Key] = kvp.Value;
        }

        foreach (var kvp in allNeededTypes)
        {
            if (kvp.Key.IsPrimitiveJsonType()) continue;

            var isRegistered = registeredTypes.Any(kvp.Key.TypeNamesEqual);
            if (!isRegistered)
            {
                var displayType = kvp.Key.StripGlobalPrefix();

                spc.ReportDiagnostic(Diagnostic.Create(
                    Descriptors.TypeNotInJsonContext,
                    kvp.Value.Location.ToLocationOrNone(),
                    displayType,
                    kvp.Value.EndpointName));
            }
        }
    }

    /// <summary>
    ///     Analyzes endpoints for union type arity violations (EOE022).
    ///     Reports Info diagnostic when endpoint exceeds Results&lt;...&gt; max arity.
    /// </summary>
    private static void AnalyzeUnionTypeArity(
        SourceProductionContext spc,
        ImmutableArray<EndpointDescriptor> endpoints)
    {
        foreach (var ep in endpoints)
        {
            // SSE endpoints always return IResult (TypedResults.ServerSentEvents) and never use Results<...>.
            if (ep.Sse.IsSse) continue;

            // Count possible response types:
            // 1. Success type (1)
            // 2. BadRequest for binding (1)
            // 3. InternalServerError safety net (1)
            // 4. UnsupportedMediaType if body present (1)
            var hasBodyBinding = ep.HasBodyOrFormBinding;
            var baseCount = 3 + (hasBodyBinding ? 1 : 0);

            var errorTypeCount = 0;
            if (!ep.ErrorInference.InferredErrorTypeNames.IsDefaultOrEmpty)
            {
                foreach (var type in ep.ErrorInference.InferredErrorTypeNames.AsImmutableArray().Distinct())
                {
                    // Failure/Unexpected map to InternalServerError (500), which is already in baseCount
                    if (type is ErrorMapping.Failure or ErrorMapping.Unexpected) continue;

                    // All others (Validation, NotFound, Conflict, etc.) map to distinct types
                    errorTypeCount++;
                }
            }

            // Total unique types
            var totalTypes = baseCount + errorTypeCount;

            if (totalTypes > ResultsUnionTypeBuilder.MaxArity || !ep.ErrorInference.InferredCustomErrors.IsDefaultOrEmpty)
            {
                spc.ReportDiagnostic(Diagnostic.Create(
                    Descriptors.TooManyResultTypes,
                    ep.HandlerLocation.ToLocationOrNone(),
                    $"{ep.HandlerContainingTypeFqn}.{ep.HandlerMethodName}",
                    totalTypes,
                    ResultsUnionTypeBuilder.MaxArity));
            }
        }
    }
}

internal static class JsonContextProvider
{
    public static IncrementalValuesProvider<JsonContextInfo> Create(IncrementalGeneratorInitializationContext context)
    {
        var provider = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList: not null },
                static (ctx, _) => TransformJsonContext(ctx));

        return provider.SelectMany(static (info, _) => info);
    }

    private static ImmutableArray<JsonContextInfo> TransformJsonContext(GeneratorSyntaxContext ctx)
    {
        if (ctx.Node is not ClassDeclarationSyntax classDecl ||
            ctx.SemanticModel.GetDeclaredSymbol(classDecl) is not INamedTypeSymbol classSymbol ||
            !InheritsFromJsonSerializerContext(classSymbol))
        {
            return ImmutableArray<JsonContextInfo>.Empty;
        }

        // Cache attributes to avoid multiple GetAttributes() calls
        var attributes = classSymbol.GetAttributes();

        // Extract all JsonSerializable types
        var serializableTypes = classSymbol.GetAttributeTypeArguments(WellKnownTypes.JsonSerializableAttribute);

        // Check for PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase or JsonSerializerDefaults.Web
        var hasCamelCasePolicy = false;
        foreach (var attr in attributes)
        {
            if (attr.AttributeClass?.ToDisplayString() != WellKnownTypes.JsonSourceGenerationOptionsAttribute) continue;

            // [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)] implies CamelCase unless explicitly overridden
            var usesWebDefaults = false;
            var hasExplicitNamingPolicy = false;
            foreach (var ctorArg in attr.ConstructorArguments)
            {
                if (ctorArg.Type is INamedTypeSymbol defaultsEnum &&
                    defaultsEnum.Name == "JsonSerializerDefaults" &&
                    defaultsEnum.GetMembers("Web").FirstOrDefault() is IFieldSymbol webField &&
                    webField.ConstantValue?.Equals(ctorArg.Value) == true)
                {
                    usesWebDefaults = true;
                    break;
                }
            }

            foreach (var namedArg in attr.NamedArguments)
            {
                if (namedArg.Key != "PropertyNamingPolicy") continue;

                hasExplicitNamingPolicy = true;
                var enumValue = namedArg.Value.Value;
                if (namedArg.Value.Type is INamedTypeSymbol enumType &&
                    enumType.GetMembers("CamelCase").FirstOrDefault() is IFieldSymbol camelCaseField &&
                    camelCaseField.ConstantValue?.Equals(enumValue) == true)
                {
                    hasCamelCasePolicy = true;
                    break;
                }
            }

            if (usesWebDefaults && !hasExplicitNamingPolicy)
                hasCamelCasePolicy = true;

            if (hasCamelCasePolicy) break;
        }

        if (serializableTypes.IsDefaultOrEmpty) return ImmutableArray<JsonContextInfo>.Empty;

        var className = classSymbol.Name;
        var location = classSymbol.Locations.FirstOrDefault() is { IsInSource: true } loc
            ? LocationInfo.From(loc)
            : default;
        var namespaceName = classSymbol.ContainingNamespace?.IsGlobalNamespace == true
            ? null
            : classSymbol.ContainingNamespace?.ToDisplayString();

        return
        [
            new JsonContextInfo(
                className,
                namespaceName,
                serializableTypes,
                hasCamelCasePolicy,
                location)
        ];
    }

    /// <summary>
    ///     Checks if a type inherits from JsonSerializerContext by walking the base type chain.
    /// </summary>
    private static bool InheritsFromJsonSerializerContext(ITypeSymbol symbol)
    {
        var current = symbol.BaseType;
        while (current is not null)
        {
            if (current.ToDisplayString() == WellKnownTypes.JsonSerializerContext) return true;

            current = current.BaseType;
        }

        return false;
    }
}
