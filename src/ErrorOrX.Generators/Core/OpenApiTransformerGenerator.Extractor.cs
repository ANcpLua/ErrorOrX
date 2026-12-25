using ANcpLua.Roslyn.Utilities.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ErrorOr.Generators;

/// <summary>
///     Metadata extraction logic for the OpenAPI transformer generator: pulls XML doc,
///     parameter definitions, and type descriptions out of the compilation.
/// </summary>
public sealed partial class OpenApiTransformerGenerator
{
    private static OpenApiEndpointInfo? ExtractOpenApiMetadata(
        GeneratorAttributeSyntaxContext ctx,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (ctx.TargetSymbol is not IMethodSymbol { IsStatic: true } method) return null;

        // Extract HTTP method and pattern from attribute
        // Combined null check: attr exists AND has a valid AttributeClass
        if (ctx.Attributes.FirstOrDefault() is not { AttributeClass: { } attrClass } attr) return null;

        var attrClassName = attrClass.ToDisplayString();

        var (httpMethod, pattern) = attrClassName switch
        {
            WellKnownTypes.GetAttribute => (WellKnownTypes.HttpMethod.Get, GetPattern(attr)),
            WellKnownTypes.PostAttribute => (WellKnownTypes.HttpMethod.Post, GetPattern(attr)),
            WellKnownTypes.PutAttribute => (WellKnownTypes.HttpMethod.Put, GetPattern(attr)),
            WellKnownTypes.DeleteAttribute => (WellKnownTypes.HttpMethod.Delete, GetPattern(attr)),
            WellKnownTypes.PatchAttribute => (WellKnownTypes.HttpMethod.Patch, GetPattern(attr)),
            WellKnownTypes.HeadAttribute => (WellKnownTypes.HttpMethod.Head, GetPattern(attr)),
            WellKnownTypes.OptionsAttribute => (WellKnownTypes.HttpMethod.Options, GetPattern(attr)),
            WellKnownTypes.TraceAttribute => (WellKnownTypes.HttpMethod.Trace, GetPattern(attr)),
            WellKnownTypes.ErrorOrEndpointAttribute => GetBaseAttributeInfo(attr),
            _ => (null, null)
        };

        if (httpMethod is null || pattern is null) return null;

        // Extract XML documentation
        var xmlDoc = method.GetDocumentationCommentXml(cancellationToken: ct);
        var (summary, description) = ParseXmlDoc(xmlDoc);
        var parameterDocs = ParseParamTags(xmlDoc);

        // Extract containing type info for tag generation
        var containingType = method.ContainingType;
        var containingTypeFqn = containingType.GetFullyQualifiedName();
        var (tagName, operationId) = EndpointNameHelper.GetEndpointIdentity(containingTypeFqn, method.Name);

        var (parameters, formFields) = ExtractParameterDefinitions(method, httpMethod, pattern);

        return new OpenApiEndpointInfo(
            operationId,
            tagName,
            summary,
            description,
            httpMethod.ToUpperInvariant(),
            pattern,
            new EquatableArray<(string, string)>(parameterDocs),
            new EquatableArray<OpenApiParameterInfo>(parameters),
            new EquatableArray<OpenApiParameterInfo>(formFields));
    }

    private static (string? summary, string? description) ParseXmlDoc(string? xml)
    {
        if (xml is null || string.IsNullOrWhiteSpace(xml)) return (null, null);

        string? summary = null;
        string? description = null;

        // Simple XML parsing for summary and remarks
        var summaryStart = xml.IndexOfOrdinal("<summary>");
        var summaryEnd = xml.IndexOfOrdinal("</summary>");
        if (summaryStart >= 0 && summaryEnd > summaryStart)
        {
            summary = xml.Substring(summaryStart + 9, summaryEnd - summaryStart - 9)
                .Trim()
                .Replace("\r\n", " ")
                .Replace('\n', ' ')
                .Trim();
        }

        var remarksStart = xml.IndexOfOrdinal("<remarks>");
        var remarksEnd = xml.IndexOfOrdinal("</remarks>");
        if (remarksStart >= 0 && remarksEnd > remarksStart)
        {
            description = xml.Substring(remarksStart + 9, remarksEnd - remarksStart - 9)
                .Trim()
                .Replace("\r\n", " ")
                .Replace('\n', ' ')
                .Trim();
        }

        return (summary, description);
    }

    private static ImmutableArray<(string ParamName, string Description)> ParseParamTags(string? xml)
    {
        if (xml is null || string.IsNullOrWhiteSpace(xml)) return ImmutableArray<(string, string)>.Empty;

        var parameters = new List<(string, string)>();
        var searchPos = 0;

        while (true)
        {
            var paramStart = xml.IndexOf("<param name=\"", searchPos, StringComparison.Ordinal);
            if (paramStart < 0) break;

            var nameStart = paramStart + 13;
            var nameEnd = xml.IndexOf('"', nameStart);
            if (nameEnd < 0) break;

            var paramName = xml.Substring(nameStart, nameEnd - nameStart);

            var contentStart = xml.IndexOf(">", nameEnd, StringComparison.Ordinal);
            if (contentStart < 0) break;

            contentStart++;

            var contentEnd = xml.IndexOf("</param>", contentStart, StringComparison.Ordinal);
            if (contentEnd < 0) break;

            var description = xml.Substring(contentStart, contentEnd - contentStart)
                .Trim()
                .Replace("\r\n", " ")
                .Replace("\n", " ")
                .Trim();
            if (!string.IsNullOrWhiteSpace(description)) parameters.Add((paramName, description));

            searchPos = contentEnd + 8;
        }

        return [.. parameters];
    }

    /// <summary>
    ///     Describes the handler's parameters from the binding <see cref="ErrorOrEndpointGenerator.BindParameters" />
    ///     computes for the generated invoker, so the document lists what the endpoint reads: route, query and header
    ///     values (also the members of an <c>[AsParameters]</c> type) as parameters, and form values and files as the
    ///     fields of the form request body. JSON bodies are left to the <c>AcceptsMetadata</c> the endpoint carries;
    ///     services, <c>HttpContext</c>, <c>CancellationToken</c>, streams, <c>IFormCollection</c> and
    ///     <c>BindAsync</c>/<c>IBindableFromHttpContext</c> types have no schema to describe.
    /// </summary>
    private static (ImmutableArray<OpenApiParameterInfo> Parameters, ImmutableArray<OpenApiParameterInfo> FormFields)
        ExtractParameterDefinitions(IMethodSymbol method, string httpMethod, string pattern)
    {
        var routeParams = RouteValidator.ExtractRouteParameters(pattern);
        var routeParamNames = routeParams
            .Select(static r => r.Name)
            .ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);

        // ErrorOrEndpoint with a method outside HttpVerb is mapped with Get's binding rules (ProcessAttributeFlow).
        var verb = HttpVerbExtensions.ParseMethodString(httpMethod) ?? HttpVerb.Get;

        // ErrorOrEndpointGenerator reports the binding diagnostics; an invalid binding generates no endpoint.
        var binding = ErrorOrEndpointGenerator.BindParameters(
            method, routeParamNames, ImmutableArray.CreateBuilder<DiagnosticInfo>(), verb);
        if (!binding.IsValid || binding.Parameters.IsDefaultOrEmpty)
            return (ImmutableArray<OpenApiParameterInfo>.Empty, ImmutableArray<OpenApiParameterInfo>.Empty);

        var parameters = ImmutableArray.CreateBuilder<OpenApiParameterInfo>();
        var formFields = ImmutableArray.CreateBuilder<OpenApiParameterInfo>();
        foreach (var parameter in binding.Parameters.AsImmutableArray())
            CollectParameterDefinitions(in parameter, routeParams, parameters, formFields);

        return (parameters.ToImmutable(), formFields.ToImmutable());
    }

    private static void CollectParameterDefinitions(
        in EndpointParameter parameter,
        ImmutableArray<RouteParameterInfo> routeParams,
        ImmutableArray<OpenApiParameterInfo>.Builder parameters,
        ImmutableArray<OpenApiParameterInfo>.Builder formFields)
    {
        var name = parameter.KeyName ?? parameter.Name;

        switch (parameter.Source)
        {
            case ParameterSource.AsParameters:
                // Constructor parameters first, then the settable properties, the order the invoker binds them in.
                foreach (var child in parameter.Children.AsImmutableArray())
                    CollectParameterDefinitions(in child, routeParams, parameters, formFields);
                if (!parameter.InitProperties.IsDefaultOrEmpty)
                {
                    foreach (var property in parameter.InitProperties.AsImmutableArray())
                        CollectParameterDefinitions(in property, routeParams, parameters, formFields);
                }

                return;

            case ParameterSource.Route or ParameterSource.Query or ParameterSource.Header:
            {
                if (GetParameterSchema(in parameter) is not { } schema) return;

                if (parameter.Source == ParameterSource.Route)
                {
                    // Route values match the template ignoring case; the document names them as the template does.
                    var routeParam = FindRouteParameter(routeParams, name);
                    parameters.Add(new OpenApiParameterInfo(routeParam?.Name ?? name, "path",
                        routeParam is not { IsOptional: true }, schema.SchemaType, schema.SchemaFormat));
                    return;
                }

                var location = parameter.Source == ParameterSource.Header ? "header" : "query";
                parameters.Add(new OpenApiParameterInfo(name, location, IsRequired(in parameter), schema.SchemaType,
                    schema.SchemaFormat, parameter.IsCollection));
                return;
            }

            case ParameterSource.FormFile:
                formFields.Add(new OpenApiParameterInfo(name, "form", IsRequired(in parameter), "string", "binary"));
                return;

            case ParameterSource.FormFiles:
                formFields.Add(new OpenApiParameterInfo(name, "form", IsRequired(in parameter), "string", "binary",
                    IsArray: true));
                return;

            case ParameterSource.Form:
            {
                // A [FromForm] record binds its constructor parameters as top-level form fields.
                if (!parameter.Children.IsDefaultOrEmpty)
                {
                    foreach (var child in parameter.Children.AsImmutableArray())
                        CollectParameterDefinitions(in child, routeParams, parameters, formFields);
                    return;
                }

                if (GetParameterSchema(in parameter) is not { } schema) return;

                formFields.Add(new OpenApiParameterInfo(name, "form", IsRequired(in parameter), schema.SchemaType,
                    schema.SchemaFormat, parameter.IsCollection));
                return;
            }

            default:
                return;
        }
    }

    /// <summary>
    ///     A value without a default that is not nullable must be sent, as in ASP.NET Core's minimal APIs; an
    ///     <c>[AsParameters]</c> property never has a default (its initializer does not count).
    /// </summary>
    private static bool IsRequired(in EndpointParameter parameter)
    {
        return !parameter.IsNullable && !parameter.HasDefaultValue;
    }

    /// <summary>
    ///     The schema of a route, query, header or form value, or of a collection's items. Enums and types with
    ///     <c>TryParse</c> travel as strings; anything else has no schema here.
    /// </summary>
    private static (string SchemaType, string? SchemaFormat)? GetParameterSchema(in EndpointParameter parameter)
    {
        if (parameter.CustomBinding is CustomBindingMethod.BindAsync or CustomBindingMethod.BindAsyncWithParam
            or CustomBindingMethod.Bindable)
        {
            return null;
        }

        var typeFqn = parameter.IsCollection ? parameter.CollectionItemTypeFqn : parameter.TypeFqn;
        if (typeFqn is null) return null;

        if (GetOpenApiSchema(typeFqn) is { } schema) return schema;

        var isEnum = parameter.IsCollection ? parameter.IsCollectionItemEnum : parameter.IsEnum;
        return isEnum || parameter.CustomBinding is CustomBindingMethod.TryParse or CustomBindingMethod.TryParseWithFormat
            ? ("string", null)
            : null;
    }

    private static RouteParameterInfo? FindRouteParameter(ImmutableArray<RouteParameterInfo> routeParams, string name)
    {
        foreach (var rp in routeParams)
        {
            if (string.Equals(rp.Name, name, StringComparison.OrdinalIgnoreCase))
                return rp;
        }

        return null;
    }

    /// <summary>
    ///     The schema of a primitive type named as <see cref="EndpointParameter.TypeFqn" /> names it
    ///     (<c>int</c>, <c>global::System.Guid</c>, <c>int?</c>), or <see langword="null" /> for any other type.
    /// </summary>
    private static (string SchemaType, string? SchemaFormat)? GetOpenApiSchema(string typeFqn)
    {
        var type = typeFqn.TrimEnd('?');
        if (type.StartsWithOrdinal("global::")) type = type.Substring("global::".Length);

        return type switch
        {
            "int" or "System.Int32" => ("integer", "int32"),
            "long" or "System.Int64" => ("integer", "int64"),
            "short" or "System.Int16" => ("integer", "int16"),
            "uint" or "System.UInt32" => ("integer", "int32"),
            "ulong" or "System.UInt64" => ("integer", "int64"),
            "ushort" or "System.UInt16" => ("integer", "int16"),
            "byte" or "System.Byte" => ("integer", "int32"),
            "sbyte" or "System.SByte" => ("integer", "int32"),
            "bool" or "System.Boolean" => ("boolean", null),
            "decimal" or "System.Decimal" => ("number", "double"),
            "double" or "System.Double" => ("number", "double"),
            "float" or "System.Single" => ("number", "float"),
            "System.Guid" => ("string", "uuid"),
            "System.DateTime" => ("string", "date-time"),
            "System.DateTimeOffset" => ("string", "date-time"),
            "System.DateOnly" => ("string", "date"),
            "System.TimeOnly" => ("string", "time"),
            "System.TimeSpan" => ("string", "duration"),
            "string" or "System.String" => ("string", null),
            _ => null
        };
    }

    /// <summary>
    ///     Maps internal schema type string to OpenApi v2.0 JsonSchemaType enum name for emission.
    /// </summary>
    private static string ToJsonSchemaTypeEnum(string schemaType)
    {
        return schemaType switch
        {
            "integer" => "JsonSchemaType.Integer",
            "number" => "JsonSchemaType.Number",
            "boolean" => "JsonSchemaType.Boolean",
            _ => "JsonSchemaType.String"
        };
    }

    private static bool IsAccessibleForTypeof(INamedTypeSymbol symbol)
    {
        for (var current = symbol; current is not null; current = current.ContainingType)
        {
            if (current.IsFileLocal) return false;
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal
                or Accessibility.ProtectedOrInternal))
            {
                return false;
            }
        }

        return true;
    }

    private static string GetOpenTypeofKey(INamedTypeSymbol symbol)
    {
        var chain = new Stack<INamedTypeSymbol>();
        for (var current = symbol; current is not null; current = current.ContainingType)
            chain.Push(current);

        var sb = new StringBuilder();
        if (symbol.ContainingNamespace is { IsGlobalNamespace: false } ns)
        {
            sb.Append(ns.ToDisplayString());
            sb.Append('.');
        }

        var first = true;
        while (chain.Count > 0)
        {
            if (!first) sb.Append('.');
            first = false;

            var part = chain.Pop();
            sb.Append(part.Name);
            if (part.TypeParameters.Length > 0)
            {
                sb.Append('<');
                if (part.TypeParameters.Length > 1)
                    sb.Append(',', part.TypeParameters.Length - 1);
                sb.Append('>');
            }
        }

        return sb.ToString();
    }

    private static TypeMetadataInfo? ExtractTypeMetadata(
        GeneratorSyntaxContext ctx,
        CancellationToken ct)
    {
        if (ctx.Node is not TypeDeclarationSyntax typeDecl) return null;

        // Skip null symbols, compiler-generated types, file-local types, and inaccessible types (CS0122)
        if (ctx.SemanticModel.GetDeclaredSymbol(typeDecl, ct) is not INamedTypeSymbol symbol ||
            symbol.IsImplicitlyDeclared ||
            !IsAccessibleForTypeof(symbol))
        {
            return null;
        }

        // Skip types without XML docs
        var xmlDoc = symbol.GetDocumentationCommentXml(cancellationToken: ct);
        if (string.IsNullOrWhiteSpace(xmlDoc)) return null;

        var (summary, _) = ParseXmlDoc(xmlDoc);
        if (summary is null) return null;

        // Emit open-generic typeof syntax (e.g. "Ns.PagedResult<>") so generic types compile without CS0246
        // and match runtime `type.GetGenericTypeDefinition()` lookups.
        var typeKey = GetOpenTypeofKey(symbol);

        return new TypeMetadataInfo(typeKey, summary);
    }

    /// <summary>
    ///     Converts a reflection-style type name to a C# typeof expression.
    ///     Example: "Namespace.Outer+Inner" → "global::Namespace.Outer.Inner"
    /// </summary>
    private static string ConvertToTypeofExpression(string reflectionName)
    {
        // Replace nested type separator (+) with C# dot notation
        var csharpName = reflectionName.Replace('+', '.');
        return $"global::{csharpName}";
    }
}
