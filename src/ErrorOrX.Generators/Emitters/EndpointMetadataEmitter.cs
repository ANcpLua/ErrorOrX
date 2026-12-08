namespace ErrorOr.Generators.Emitters;

/// <summary>
///     Shared metadata emission logic for both grouped and ungrouped endpoints.
///     Ensures consistent AOT-compatible metadata emission across all endpoint types.
/// </summary>
internal static class EndpointMetadataEmitter
{
    /// <summary>
    ///     Emits all endpoint metadata: tags, accepts, produces, and middleware.
    ///     Call this after emitting WithName().
    /// </summary>
    /// <param name="code">StringBuilder to append to.</param>
    /// <param name="ep">The endpoint descriptor.</param>
    /// <param name="indent">Indentation string (e.g., "            " for ungrouped, "                " for grouped).</param>
    public static void EmitEndpointMetadata(
        StringBuilder code,
        in EndpointDescriptor ep,
        string indent)
    {
        // Get tag name from endpoint identity
        var (tagName, _) = EndpointNameHelper.GetEndpointIdentity(ep.HandlerContainingTypeFqn, ep.HandlerMethodName);

        // 1. Tags for OpenAPI grouping
        code.AppendLine($"{indent}.WithTags(\"{tagName}\")");

        // 2. Deprecation metadata from [Obsolete] attribute
        EmitDeprecationMetadata(code, in ep, indent);

        // 3. Accepts metadata (Content-Type for request body)
        EmitAcceptsMetadata(code, in ep, indent);

        // 4. Produces metadata (OpenAPI response types)
        EmitProducesMetadata(code, in ep, indent);

        // 5. Middleware fluent calls
        var middleware = ep.Middleware;
        EmitMiddlewareCalls(code, in middleware, indent);
    }

    /// <summary>
    ///     Emits AcceptsMetadata for body or form parameters.
    ///     AOT-safe: Uses WithMetadata instead of .Accepts() which requires RouteHandlerBuilder.
    /// </summary>
    private static void EmitAcceptsMetadata(StringBuilder code, in EndpointDescriptor ep, string indent)
    {
        EndpointParameter? bodyParam = null;
        var hasFormParams = false;
        var hasFormFileParams = false;

        foreach (var p in ep.EnumerateAllParameters())
        {
            if (bodyParam is null && p.Source == ParameterSource.Body)
                bodyParam = p;

            if (p.Source.IsFormRelated())
            {
                hasFormParams = true;
                if (p.Source is ParameterSource.FormFile or ParameterSource.FormFiles)
                    hasFormFileParams = true;
            }
        }

        // Append form (not interpolation) so the emitted `new[] { "..." }` braces stay literal
        // instead of needing `{{ }}` escaping.
        if (bodyParam is { } body)
            code.Append(indent)
                .Append(".WithMetadata(new global::Microsoft.AspNetCore.Http.Metadata.AcceptsMetadata(new[] { \"")
                .Append(WellKnownTypes.Constants.ContentTypeJson)
                .Append("\" }, typeof(")
                .Append(body.NonNullTypeFqn)
                .AppendLine(")))");
        else if (hasFormParams)
        {
            code.Append(indent)
                .Append(".WithMetadata(new global::Microsoft.AspNetCore.Http.Metadata.AcceptsMetadata(new[] { \"")
                .Append(WellKnownTypes.Constants.ContentTypeFormData)
                .Append('"');
            if (!hasFormFileParams)
            {
                code.Append(", \"")
                    .Append(WellKnownTypes.Constants.ContentTypeFormUrlEncoded)
                    .Append('"');
            }

            code.AppendLine(" }, typeof(object)))");
        }
    }

    /// <summary>
    ///     Emits ProducesResponseTypeMetadata for OpenAPI documentation.
    ///     AOT-safe: Uses WithMetadata instead of .Produces().
    /// </summary>
    /// <remarks>
    ///     The endpoint is mapped as a <c>RequestDelegate</c>, so <c>RequestDelegateFactory</c> never reads the
    ///     <c>Results&lt;...&gt;</c> union and these lines are the endpoint's only response metadata. They therefore
    ///     state what the generated code returns: a response without a body is typed <c>void</c> (ApiExplorer drops an
    ///     entry whose type is <c>null</c>), an SSE stream is <c>SseItem&lt;T&gt;</c> like
    ///     <c>ServerSentEventsResult&lt;T&gt;</c> declares it, and 400 names the union's 400 member.
    /// </remarks>
    private static void EmitProducesMetadata(StringBuilder code, in EndpointDescriptor ep, string indent)
    {
        var hasBodyBinding = ep.HasBodyOrFormBinding;

        var unionResult = ResultsUnionTypeBuilder.ComputeReturnType(
            ep.SuccessTypeFqn,
            ep.SuccessKind,
            ep.ErrorInference.InferredErrorTypeNames,
            ep.ErrorInference.InferredCustomErrors,
            ep.ErrorInference.DeclaredProducesErrors,
            hasBodyBinding,
            ep.IsAcceptedResponse,
            ep.Middleware,
            ep.HasParameterValidation);

        if (ep.Sse.IsSse)
        {
            // SSE endpoints stream 200 text/event-stream on success and still return ProblemDetails on error.
            code.Append(indent)
                .Append(".WithMetadata(new ")
                .Append(WellKnownTypes.Fqn.ProducesResponseTypeMetadata)
                .Append("(200, typeof(")
                .Append(ep.Sse.SseItemTypeFqn is { } itemFqn
                    ? $"global::System.Net.ServerSentEvents.SseItem<{itemFqn.TrimEnd('?')}>"
                    : "void")
                .AppendLine("), new[] { \"text/event-stream\" }))");
        }
        else
        {
            var successInfo = ResultsUnionTypeBuilder.GetSuccessResponseInfo(
                ep.SuccessTypeFqn,
                ep.SuccessKind,
                ep.IsAcceptedResponse);

            // Success response
            EmitProducesMetadataLine(code, indent, successInfo.StatusCode,
                successInfo.HasBody ? ep.SuccessTypeFqn.TrimEnd('?') : null,
                WellKnownTypes.Constants.ContentTypeJson);
        }

        // Error responses. 400 is ValidationProblem (HttpValidationProblemDetails) when the endpoint can report
        // validation errors and BadRequest<ProblemDetails> otherwise, the same choice BindFail and the union make.
        var badRequestTypeFqn = unionResult.UsesValidationProblemFor400
            ? WellKnownTypes.Fqn.HttpValidationProblemDetails
            : WellKnownTypes.Fqn.ProblemDetails;
        foreach (var statusCode in unionResult.ExplicitProduceCodes.AsImmutableArray())
        {
            EmitProducesMetadataLine(code, indent, statusCode,
                statusCode == 400 ? badRequestTypeFqn : WellKnownTypes.Fqn.ProblemDetails,
                WellKnownTypes.Constants.ContentTypeProblemJson);
        }
    }

    /// <summary>
    ///     Emits a single ProducesResponseTypeMetadata line; a response without a body is typed <c>void</c>, as the
    ///     framework's own <c>NoContent</c> and <c>Ok</c> results declare it.
    /// </summary>
    private static void EmitProducesMetadataLine(StringBuilder code, string indent, int statusCode, string? typeFqn,
        string contentType)
    {
        code.AppendLine(typeFqn is not null
            ? $"{indent}.WithMetadata(new {WellKnownTypes.Fqn.ProducesResponseTypeMetadata}({statusCode}, typeof({typeFqn}), new[] {{ \"{contentType}\" }}))"
            : $"{indent}.WithMetadata(new {WellKnownTypes.Fqn.ProducesResponseTypeMetadata}({statusCode}, typeof(void)))");
    }

    /// <summary>
    ///     Emits middleware fluent calls based on BCL attributes detected on the endpoint.
    ///     Dispatches to per-concern methods for maintainability.
    /// </summary>
    private static void EmitMiddlewareCalls(StringBuilder code, in MiddlewareInfo middleware, string indent)
    {
        if (!middleware.HasAny) return;

        EmitAuthMiddleware(code, in middleware, indent);
        EmitRateLimitingMiddleware(code, in middleware, indent);
        EmitOutputCacheMiddleware(code, in middleware, indent);
        EmitCorsMiddleware(code, in middleware, indent);
    }

    /// <summary>
    ///     Emits authorization middleware: [Authorize] / [Authorize("Policy")] / [AllowAnonymous].
    /// </summary>
    private static void EmitAuthMiddleware(StringBuilder code, in MiddlewareInfo middleware, string indent)
    {
        if (middleware.AllowAnonymous)
        {
            code.AppendLine($"{indent}.AllowAnonymous()");
        }
        else if (middleware.RequiresAuthorization)
        {
            var policies = middleware.AuthorizationPolicies.AsImmutableArray();
            if (policies.IsDefaultOrEmpty)
                code.AppendLine($"{indent}.RequireAuthorization()");
            else if (policies.Length == 1)
                code.AppendLine($"{indent}.RequireAuthorization(\"{policies[0]}\")");
            else
                code.AppendLine(
                    $"{indent}.RequireAuthorization({string.Join(", ", policies.Select(static p => $"\"{p}\""))})");
        }
    }

    /// <summary>
    ///     Emits rate limiting middleware: [EnableRateLimiting("policy")] / [DisableRateLimiting].
    ///     There is no parameterless `.RequireRateLimiting()` endpoint convention overload —
    ///     `RateLimiterEndpointConventionBuilderExtensions` requires either a policy name (string)
    ///     or an `IRateLimiterPolicy&lt;T&gt;` instance. `EnableRateLimitingAttribute` mirrors that
    ///     contract by exposing only a `string`-arg constructor, so a missing policy can only arise
    ///     from `[EnableRateLimiting(null!)]` — deliberate null-forgiving by the consumer. In that
    ///     case the emitter refuses to emit anything: producing `.RequireRateLimiting()` would fail
    ///     the consumer's build with CS1061, and producing `.RequireRateLimiting("")` would attach
    ///     a non-existent policy at runtime. Both are worse than silently dropping a state the C#
    ///     attribute contract already disallows.
    /// </summary>
    private static void EmitRateLimitingMiddleware(StringBuilder code, in MiddlewareInfo middleware, string indent)
    {
        if (middleware.DisableRateLimiting)
            code.AppendLine($"{indent}.DisableRateLimiting()");
        else if (middleware is { EnableRateLimiting: true, RateLimitingPolicy: { } policy })
            code.AppendLine($"{indent}.RequireRateLimiting(\"{policy}\")");
    }

    /// <summary>
    ///     Emits output cache middleware: [OutputCache] / [OutputCache(Duration = 60)] / [OutputCache(PolicyName = "x")].
    /// </summary>
    private static void EmitOutputCacheMiddleware(StringBuilder code, in MiddlewareInfo middleware, string indent)
    {
        if (!middleware.EnableOutputCache) return;

        if (middleware.OutputCachePolicy is not null)
            code.AppendLine($"{indent}.CacheOutput(\"{middleware.OutputCachePolicy}\")");
        else if (middleware.OutputCacheDuration is { } duration)
            code.AppendLine(
                $"{indent}.CacheOutput(p => p.Expire(global::System.TimeSpan.FromSeconds({duration})))");
        else
            code.AppendLine($"{indent}.CacheOutput()");
    }

    /// <summary>
    ///     Emits CORS middleware: [EnableCors("policy")] / [EnableCors] / [DisableCors].
    ///     [DisableCors] has no fluent endpoint convention — `CorsEndpointConventionBuilderExtensions`
    ///     exposes only `RequireCors` overloads. The framework-supported way to disable CORS on a
    ///     single endpoint is to attach a `DisableCorsAttribute` instance as endpoint metadata; the
    ///     CORS middleware checks `ICorsMetadata` and short-circuits on `IDisableCorsAttribute`.
    ///     A naive `.DisableCors()` emission would fail the consumer's build with CS1061.
    /// </summary>
    private static void EmitCorsMiddleware(StringBuilder code, in MiddlewareInfo middleware, string indent)
    {
        if (middleware.DisableCors)
            code.AppendLine($"{indent}.WithMetadata(new global::Microsoft.AspNetCore.Cors.DisableCorsAttribute())");
        else if (middleware.EnableCors)
            code.AppendLine(middleware.CorsPolicy is not null
                ? $"{indent}.RequireCors(\"{middleware.CorsPolicy}\")"
                : $"{indent}.RequireCors()");
    }

    /// <summary>
    ///     Emits deprecation metadata from [Obsolete] attribute.
    ///     Adds ObsoleteAttribute metadata to the endpoint for OpenAPI documentation.
    /// </summary>
    private static void EmitDeprecationMetadata(StringBuilder code, in EndpointDescriptor ep, string indent)
    {
        if (!ep.Deprecation.IsDeprecated) return;

        var message = ep.Deprecation.Message;
        if (message is not null)
        {
            // Escape any quotes in the message
            var escapedMessage = message.Replace("\"", "\\\"");
            code.AppendLine($"{indent}.WithMetadata(new global::System.ObsoleteAttribute(\"{escapedMessage}\"))");
        }
        else
        {
            code.AppendLine($"{indent}.WithMetadata(new global::System.ObsoleteAttribute())");
        }
    }
}
