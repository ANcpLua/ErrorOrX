using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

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
            collectValidatableProperties: true,
            hasDefaultValue: parameter.HasExplicitDefaultValue,
            explicitDefaultValue: parameter.HasExplicitDefaultValue ? parameter.ExplicitDefaultValue : null);
    }

    /// <summary>
    ///     Extracts binding metadata from a public settable/init property of an <c>[AsParameters]</c> type.
    ///     Per ASP.NET Core's <c>PropertyAsParameterInfo</c>, a property's field initializer is NOT a binding
    ///     default — optionality comes from nullability only (a non-nullable property is required).
    /// </summary>
    private static ParameterMeta CreateParameterMetaFromProperty(IPropertySymbol property)
    {
        return CreateSymbolMeta(property, property.Type, property.NullableAnnotation,
            collectValidatableProperties: false,
            hasDefaultValue: false,
            explicitDefaultValue: null);
    }

    private static ParameterMeta CreateSymbolMeta(
        ISymbol symbol,
        ITypeSymbol type,
        NullableAnnotation nullableAnnotation,
        bool collectValidatableProperties,
        bool hasDefaultValue,
        object? explicitDefaultValue)
    {
        var typeFqn = type.GetFullyQualifiedName();

        var flags = BuildFlags(symbol, type, nullableAnnotation);
        var specialKind = DetectSpecialKind(type);

        var (isCollection, itemType, itemPrimitiveKind) = AnalyzeCollectionType(type);
        if (isCollection) flags |= ParameterFlags.Collection;

        string? defaultValueLiteral = null;
        if (hasDefaultValue)
        {
            flags |= ParameterFlags.HasDefaultValue;
            defaultValueLiteral = FormatDefaultValueLiteral(
                explicitDefaultValue,
                type,
                flags.HasFlag(ParameterFlags.NonNullableValueType));
        }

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
            validatableProperties,
            defaultValueLiteral);
    }

    private static string FormatDefaultValueLiteral(object? value, ITypeSymbol type, bool isNonNullableValueType)
    {
        var underlying = type.UnwrapNullable();
        var underlyingFqn = underlying.GetFullyQualifiedName();

        if (value is null)
            return isNonNullableValueType ? $"default({underlyingFqn})" : "default";

        if (underlying.TypeKind == TypeKind.Enum)
            return $"({underlyingFqn})({FormatPrimitiveLiteral(value, underlyingFqn, isNonNullableValueType)})";

        return FormatPrimitiveLiteral(value, underlyingFqn, isNonNullableValueType);
    }

    private static string FormatPrimitiveLiteral(object value, string underlyingFqn, bool isNonNullableValueType) => value switch
    {
        bool b => b ? "true" : "false",
        string s => SymbolDisplay.FormatLiteral(s, quote: true),
        char c => SymbolDisplay.FormatLiteral(c, quote: true),
        sbyte sb => $"((sbyte){sb.ToString(CultureInfo.InvariantCulture)})",
        byte b => $"((byte){b.ToString(CultureInfo.InvariantCulture)})",
        short sh => $"((short){sh.ToString(CultureInfo.InvariantCulture)})",
        ushort ush => $"((ushort){ush.ToString(CultureInfo.InvariantCulture)})",
        int i => i == int.MinValue ? "int.MinValue" : i.ToString(CultureInfo.InvariantCulture),
        uint u => $"{u.ToString(CultureInfo.InvariantCulture)}U",
        long l => l == long.MinValue ? "long.MinValue" : $"{l.ToString(CultureInfo.InvariantCulture)}L",
        ulong ul => $"{ul.ToString(CultureInfo.InvariantCulture)}UL",
        float f when float.IsNaN(f) => "float.NaN",
        float f when float.IsPositiveInfinity(f) => "float.PositiveInfinity",
        float f when float.IsNegativeInfinity(f) => "float.NegativeInfinity",
        float f => $"{f.ToString("R", CultureInfo.InvariantCulture)}F",
        double d when double.IsNaN(d) => "double.NaN",
        double d when double.IsPositiveInfinity(d) => "double.PositiveInfinity",
        double d when double.IsNegativeInfinity(d) => "double.NegativeInfinity",
        double d => $"{d.ToString("R", CultureInfo.InvariantCulture)}D",
        decimal m => $"{m.ToString(CultureInfo.InvariantCulture)}M",
        _ => isNonNullableValueType ? $"default({underlyingFqn})" : "default"
    };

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
