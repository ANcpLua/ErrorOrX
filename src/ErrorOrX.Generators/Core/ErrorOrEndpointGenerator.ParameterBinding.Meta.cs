using Microsoft.CodeAnalysis;

namespace ErrorOr.Generators;

/// <summary>
///     Partial class containing symbol-to-meta extraction for parameter binding.
///     Converts <see cref="IParameterSymbol" /> into <see cref="ParameterMeta" /> for downstream classification.
/// </summary>
public sealed partial class ErrorOrEndpointGenerator
{
    private static ParameterMeta CreateParameterMeta(IParameterSymbol parameter)
    {
        return CreateSymbolMeta(parameter, parameter.Type, parameter.NullableAnnotation,
            collectValidatableProperties: true);
    }

    /// <summary>
    ///     Extracts binding metadata from a public settable/init property of an <c>[AsParameters]</c> type.
    ///     Per ASP.NET Core's <c>PropertyAsParameterInfo</c>, a property's field initializer is NOT a binding
    ///     default — optionality comes from nullability only (a non-nullable property is required).
    /// </summary>
    private static ParameterMeta CreateParameterMetaFromProperty(IPropertySymbol property)
    {
        return CreateSymbolMeta(property, property.Type, property.NullableAnnotation,
            collectValidatableProperties: false);
    }

    private static ParameterMeta CreateSymbolMeta(
        ISymbol symbol,
        ITypeSymbol type,
        NullableAnnotation nullableAnnotation,
        bool collectValidatableProperties)
    {
        var typeFqn = type.GetFullyQualifiedName();

        var flags = BuildFlags(symbol, type, nullableAnnotation);
        var specialKind = DetectSpecialKind(type);

        var (isCollection, itemType, itemPrimitiveKind) = AnalyzeCollectionType(type);
        if (isCollection) flags |= ParameterFlags.Collection;

        // Determine bound name based on explicit attribute or default to symbol name
        var boundName = DetermineBoundName(symbol, flags);

        var serviceKey = flags.HasFlag(ParameterFlags.FromKeyedServices)
            ? ExtractKeyFromKeyedServiceAttribute(symbol)
            : null;

        var validatableProperties = collectValidatableProperties && flags.HasFlag(ParameterFlags.RequiresValidation)
            ? ErrorOrContext.CollectValidatableProperties(type)
            : default;

        return new ParameterMeta(
            symbol.Name,
            typeFqn,
            TryGetRoutePrimitiveKind(type),
            flags,
            specialKind,
            serviceKey,
            boundName,
            itemType?.GetFullyQualifiedName(),
            itemPrimitiveKind,
            DetectCustomBinding(type),
            DetectEmptyBodyBehavior(symbol),
            validatableProperties);
    }

    private static ParameterFlags BuildFlags(ISymbol parameter, ITypeSymbol type, NullableAnnotation nullableAnnotation)
    {
        var flags = ParameterFlags.None;

        if (ErrorOrContext.HasAttribute(parameter, WellKnownTypes.FromBodyAttribute))
            flags |= ParameterFlags.FromBody;

        if (ErrorOrContext.HasAttribute(parameter, WellKnownTypes.FromRouteAttribute))
            flags |= ParameterFlags.FromRoute;

        if (ErrorOrContext.HasAttribute(parameter, WellKnownTypes.FromQueryAttribute))
            flags |= ParameterFlags.FromQuery;

        if (ErrorOrContext.HasAttribute(parameter, WellKnownTypes.FromHeaderAttribute))
            flags |= ParameterFlags.FromHeader;

        if (ErrorOrContext.HasAttribute(parameter, WellKnownTypes.FromFormAttribute))
            flags |= ParameterFlags.FromForm;

        if (ErrorOrContext.HasAttribute(parameter, WellKnownTypes.FromServicesAttribute))
            flags |= ParameterFlags.FromServices;

        if (ErrorOrContext.HasAttribute(parameter, WellKnownTypes.FromKeyedServicesAttribute))
            flags |= ParameterFlags.FromKeyedServices;

        if (ErrorOrContext.HasAttribute(parameter, WellKnownTypes.AsParametersAttribute))
            flags |= ParameterFlags.AsParameters;

        var (isNullable, isNonNullableValueType) = GetParameterNullability(type, nullableAnnotation);
        if (isNullable) flags |= ParameterFlags.Nullable;

        if (isNonNullableValueType) flags |= ParameterFlags.NonNullableValueType;

        if (ErrorOrContext.RequiresValidation(type)) flags |= ParameterFlags.RequiresValidation;

        return flags;
    }

    private static SpecialParameterKind DetectSpecialKind(ITypeSymbol type)
    {
        if (ErrorOrContext.IsHttpContext(type)) return SpecialParameterKind.HttpContext;

        if (ErrorOrContext.IsCancellationToken(type)) return SpecialParameterKind.CancellationToken;

        if (ErrorOrContext.IsFormFile(type)) return SpecialParameterKind.FormFile;

        if (ErrorOrContext.IsFormFileCollection(type)) return SpecialParameterKind.FormFileCollection;

        if (ErrorOrContext.IsFormCollection(type)) return SpecialParameterKind.FormCollection;

        if (ErrorOrContext.IsStream(type)) return SpecialParameterKind.Stream;

        return ErrorOrContext.IsPipeReader(type) ? SpecialParameterKind.PipeReader : SpecialParameterKind.None;
    }

    private static string DetermineBoundName(ISymbol parameter, ParameterFlags flags)
    {
        // Try to get explicit name from binding attribute
        if (flags.HasFlag(ParameterFlags.FromRoute))
        {
            return TryGetAttributeName(parameter, WellKnownTypes.FromRouteAttribute) ??
                   parameter.Name;
        }

        if (flags.HasFlag(ParameterFlags.FromQuery))
        {
            return TryGetAttributeName(parameter, WellKnownTypes.FromQueryAttribute) ??
                   parameter.Name;
        }

        if (flags.HasFlag(ParameterFlags.FromHeader))
        {
            return TryGetAttributeName(parameter, WellKnownTypes.FromHeaderAttribute) ??
                   parameter.Name;
        }

        if (flags.HasFlag(ParameterFlags.FromForm))
            return TryGetAttributeName(parameter, WellKnownTypes.FromFormAttribute) ?? parameter.Name;

        return parameter.Name;
    }
}
