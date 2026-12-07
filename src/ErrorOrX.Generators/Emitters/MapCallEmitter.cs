namespace ErrorOr.Generators.Emitters;

/// <summary>
///     Shared helpers for emitting endpoint map calls (grouped and ungrouped).
///     Eliminates duplication of the map call line, WithName, and closing pattern.
/// </summary>
/// <remarks>
///     Every endpoint is mapped through the <c>RequestDelegate</c> overloads of <c>MapGet</c>/<c>MapPost</c>/…/
///     <c>MapMethods</c>. They carry no <c>[RequiresUnreferencedCode]</c>/<c>[RequiresDynamicCode]</c> and never run
///     <c>RequestDelegateFactory</c>, which cannot build an endpoint under Native AOT. The <c>Delegate</c> overloads would
///     go through that factory, because ASP.NET Core's Request Delegate Generator only intercepts calls written in user
///     source, not calls another generator emits. The endpoint's <c>MethodInfo</c> is added as metadata so that
///     <c>EndpointMetadataApiDescriptionProvider</c>, which skips endpoints without one, lists it in the OpenAPI document;
///     the response and request shapes come from the explicit metadata of <see cref="EndpointMetadataEmitter" />.
/// </remarks>
internal static class MapCallEmitter
{
    /// <summary>
    ///     Emits the request delegate, the opening map call line, WithName and the MethodInfo metadata.
    ///     <c>global::Microsoft.AspNetCore.Http.RequestDelegate __rd{index} = Invoke_Ep{index};</c>
    ///     <c>var __ep{index} = {target}.MapGet(@"{pattern}", __rd{index})</c>
    ///     <c>    .WithName("{operationId}")</c>
    ///     <c>    .WithMetadata(__rd{index}.Method)</c>
    /// </summary>
    public static void EmitMapCallStart(
        StringBuilder code,
        in EndpointDescriptor ep,
        string target,
        string pattern,
        int index,
        string indent)
    {
        var httpMethodStr = ep.HttpMethod;
        var useMapMethods = ep.CustomHttpMethod is not null || ep.HttpVerb.ToMapMethod() == "MapMethods";

        code.AppendLine($"{indent}{WellKnownTypes.Fqn.RequestDelegate} __rd{index} = Invoke_Ep{index};");
        code.AppendLine(useMapMethods
            ? $"{indent}var __ep{index} = {target}.MapMethods(@\"{pattern}\", new[] {{ \"{httpMethodStr}\" }}, __rd{index})"
            : $"{indent}var __ep{index} = {target}.{ep.HttpVerb.ToMapMethod()}(@\"{pattern}\", __rd{index})");

        var (_, operationId) =
            EndpointNameHelper.GetEndpointIdentity(ep.HandlerContainingTypeFqn, ep.HandlerMethodName);
        code.AppendLine($"{indent}    .WithName(\"{operationId}\")");
        code.AppendLine($"{indent}    .WithMetadata(__rd{index}.Method)");
    }

    /// <summary>
    ///     Emits the closing semicolon and endpoint builder registration.
    /// </summary>
    public static void EmitMapCallEnd(
        StringBuilder code,
        int index,
        string indent)
    {
        code.AppendLine($"{indent}    ;");
        code.AppendLine($"{indent}__endpointBuilders.Add(__ep{index});");
    }
}
