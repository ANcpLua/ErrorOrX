using ANcpLua.Roslyn.Utilities.Models;

namespace ErrorOr.Generators;

/// <summary>
///     Deprecation metadata extracted from <see cref="ObsoleteAttribute" /> on a handler method.
/// </summary>
internal readonly record struct DeprecationInfo(bool IsDeprecated, string? Message = null);

/// <summary>
///     Classifies the success response type for HTTP status code mapping.
/// </summary>
internal enum SuccessKind
{
    Payload,
    Success,
    Created,
    Updated,
    Deleted
}

/// <summary>
///     Success response information for OpenAPI metadata.
/// </summary>
internal readonly record struct SuccessResponseInfo(
    string ResultTypeFqn,
    int StatusCode,
    bool HasBody,
    string Factory);

/// <summary>
///     Result of union type computation.
/// </summary>
internal readonly record struct UnionTypeResult(
    bool CanUseUnion,
    string ReturnTypeFqn,
    EquatableArray<int> ExplicitProduceCodes,
    bool UsesValidationProblemFor400 = false);

/// <summary>
///     Complete descriptor for an ErrorOr endpoint used for code generation.
/// </summary>
internal readonly record struct EndpointDescriptor(
    HttpVerb HttpVerb,
    string Pattern,
    string SuccessTypeFqn,
    SuccessKind SuccessKind,
    bool IsAsync,
    string HandlerContainingTypeFqn,
    string HandlerMethodName,
    EquatableArray<EndpointParameter> HandlerParameters,
    ErrorInferenceInfo ErrorInference,
    SseInfo Sse = default,
    bool IsAcceptedResponse = false,
    string? LocationIdPropertyName = null,
    MiddlewareInfo Middleware = default,
    VersioningInfo Versioning = default,
    RouteGroupInfo RouteGroup = default,
    DeprecationInfo Deprecation = default,
    string? CustomHttpMethod = null,
    LocationInfo HandlerLocation = default)
{
    /// <summary>Gets the HTTP method string for emission (e.g., "GET", "POST", or custom like "CONNECT").</summary>
    public string HttpMethod => CustomHttpMethod ?? HttpVerb.ToHttpString();

    /// <summary>
    ///     Enumerates all top-level handler parameters and recursively yields any nested
    ///     <c>[AsParameters]</c> / form-DTO constructor children and init properties.
    /// </summary>
    public IEnumerable<EndpointParameter> EnumerateAllParameters()
    {
        return EnumerateRecursive(HandlerParameters);

        static IEnumerable<EndpointParameter> EnumerateRecursive(EquatableArray<EndpointParameter> parameters)
        {
            foreach (var p in parameters.AsImmutableArray())
            {
                yield return p;

                if (!p.Children.IsDefaultOrEmpty)
                {
                    foreach (var child in EnumerateRecursive(p.Children))
                        yield return child;
                }

                if (!p.InitProperties.IsDefaultOrEmpty)
                {
                    foreach (var prop in EnumerateRecursive(p.InitProperties))
                        yield return prop;
                }
            }
        }
    }

    /// <summary>
    ///     Returns true if any parameter (including nested <c>[AsParameters]</c> members) is bound from the JSON body.
    /// </summary>
    public bool HasBodyParam
    {
        get
        {
            foreach (var p in EnumerateAllParameters())
            {
                if (p.Source == ParameterSource.Body)
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    ///     Returns true if any parameter is bound from form-related sources.
    /// </summary>
    public bool HasFormParams
    {
        get
        {
            foreach (var p in EnumerateAllParameters())
            {
                if (p.Source.IsFormRelated())
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    ///     Returns true if any parameter is an uploaded file (<c>IFormFile</c> / <c>IFormFileCollection</c>).
    /// </summary>
    public bool HasFormFileParams
    {
        get
        {
            foreach (var p in EnumerateAllParameters())
            {
                if (p.Source is ParameterSource.FormFile or ParameterSource.FormFiles)
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    ///     Returns true if endpoint has body or form binding (for OpenAPI and validation).
    ///     Uses single-pass enumeration to avoid multiple iterations.
    /// </summary>
    public bool HasBodyOrFormBinding
    {
        get
        {
            foreach (var p in EnumerateAllParameters())
            {
                if (p.Source == ParameterSource.Body || p.Source.IsFormRelated())
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    ///     Returns true if any parameter uses BindAsync custom binding.
    /// </summary>
    public bool HasBindAsyncParam
    {
        get
        {
            foreach (var p in EnumerateAllParameters())
            {
                if (p.CustomBinding is CustomBindingMethod.BindAsync or CustomBindingMethod.BindAsyncWithParam)
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    ///     Returns true if any parameter requires DataAnnotations validation.
    /// </summary>
    public bool HasParameterValidation
    {
        get
        {
            foreach (var p in EnumerateAllParameters())
            {
                if (p.RequiresValidation)
                    return true;
            }

            return false;
        }
    }
}
