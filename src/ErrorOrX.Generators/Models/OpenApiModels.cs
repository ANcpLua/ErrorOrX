using ANcpLua.Roslyn.Utilities.Models;

namespace ErrorOr.Generators;

/// <summary>
///     Information about a user-defined JsonSerializerContext.
/// </summary>
internal readonly record struct JsonContextInfo(
    string ClassName,
    string? Namespace,
    EquatableArray<string> SerializableTypes,
    bool HasCamelCasePolicy,
    LocationInfo Location = default);

/// <summary>
///     A parameter (<c>path</c>, <c>query</c>, <c>header</c>) or form field (<c>form</c>) for OpenAPI documentation.
///     When <see cref="IsArray" /> is set, <see cref="SchemaType" /> and <see cref="SchemaFormat" /> describe the items.
/// </summary>
internal readonly record struct OpenApiParameterInfo(
    string Name,
    string Location,
    bool Required,
    string SchemaType,
    string? SchemaFormat,
    bool IsArray = false);

/// <summary>
///     Immutable endpoint info for OpenAPI generation.
/// </summary>
internal readonly record struct OpenApiEndpointInfo(
    string OperationId,
    string TagName,
    string? Summary,
    string? Description,
    string HttpMethod,
    string Pattern,
    EquatableArray<(string ParamName, string Description)> ParameterDocs,
    EquatableArray<OpenApiParameterInfo> Parameters,
    EquatableArray<OpenApiParameterInfo> FormFields);

/// <summary>
///     Immutable type metadata for schema generation.
/// </summary>
internal readonly record struct TypeMetadataInfo(
    string TypeKey,
    string Description);
