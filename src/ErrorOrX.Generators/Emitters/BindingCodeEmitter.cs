namespace ErrorOr.Generators.Emitters;

/// <summary>
///     Emits the per-parameter C# binding code consumed by the generated <c>Invoke_Ep{N}</c>
///     methods. Partial across:
///     <list type="bullet">
///         <item><c>BindingCodeEmitter.cs</c> — Dispatcher, Route, and special / service / form-file bindings.</item>
///         <item><c>BindingCodeEmitter.Query.cs</c> — Query and Header bindings (scalar + collection).</item>
///         <item><c>BindingCodeEmitter.Body.cs</c> — Body, Form (DTO + scalar), and AsParameters expansion.</item>
///         <item>
///             <c>BindingCodeEmitter.Parsing.cs</c> — Shared <c>BuildArgumentExpression</c>,
///             <c>GetTryParseExpression</c>, validation dict builder.
///         </item>
///     </list>
/// </summary>
internal static partial class BindingCodeEmitter
{
    /// <summary>
    ///     Emits parameter binding code and returns whether BindFail helper is used.
    /// </summary>
    internal static bool EmitParameterBinding(StringBuilder code, in EndpointParameter param, string paramName,
        string bindFailFn, bool isAsync)
    {
        var source = param.Source;

        if (source == ParameterSource.Route) return EmitRouteBinding(code, in param, paramName, bindFailFn, isAsync);
        if (source == ParameterSource.Query) return EmitQueryBinding(code, in param, paramName, bindFailFn, isAsync);
        if (source == ParameterSource.Header) return EmitHeaderBinding(code, in param, paramName, bindFailFn, isAsync);
        if (source == ParameterSource.Body) return EmitBodyBinding(code, in param, paramName, bindFailFn);
        if (source == ParameterSource.Service) return EmitServiceBinding(code, in param, paramName);
        if (source == ParameterSource.KeyedService) return EmitKeyedServiceBinding(code, in param, paramName);
        if (source == ParameterSource.HttpContext) return EmitHttpContextBinding(code, paramName);
        if (source == ParameterSource.CancellationToken) return EmitCancellationTokenBinding(code, paramName);
        if (source == ParameterSource.Stream) return EmitStreamBinding(code, paramName);
        if (source == ParameterSource.PipeReader) return EmitPipeReaderBinding(code, paramName);
        if (source == ParameterSource.FormFile) return EmitFormFileBinding(code, in param, paramName, bindFailFn, isAsync);
        if (source == ParameterSource.FormFiles) return EmitFormFilesBinding(code, paramName);
        if (source == ParameterSource.FormCollection) return EmitFormCollectionBinding(code, paramName);
        if (source == ParameterSource.Form) return EmitFormBinding(code, in param, paramName, bindFailFn, isAsync);
        if (source == ParameterSource.AsParameters)
            return EmitAsParametersBinding(code, in param, paramName, bindFailFn, isAsync);

        throw new ArgumentOutOfRangeException(nameof(param), $"Unknown parameter source: {source}");
    }

    private static bool EmitServiceBinding(StringBuilder code, in EndpointParameter param, string paramName)
    {
        var nonNullFqn = param.TypeFqn.TrimEnd('?');
        var method = param.IsNullable || param.HasDefaultValue ? "GetService" : "GetRequiredService";
        code.AppendLine($"            var {paramName} = ctx.RequestServices.{method}<{nonNullFqn}>();");
        return false;
    }

    private static bool EmitKeyedServiceBinding(StringBuilder code, in EndpointParameter param, string paramName)
    {
        var nonNullFqn = param.TypeFqn.TrimEnd('?');
        var method = param.IsNullable || param.HasDefaultValue ? "GetKeyedService" : "GetRequiredKeyedService";
        code.AppendLine(
            $"            var {paramName} = ctx.RequestServices.{method}<{nonNullFqn}>({param.KeyName});");
        return false;
    }

    private static bool EmitHttpContextBinding(StringBuilder code, string paramName)
    {
        code.AppendLine($"            var {paramName} = ctx;");
        return false;
    }

    private static bool EmitCancellationTokenBinding(StringBuilder code, string paramName)
    {
        code.AppendLine($"            var {paramName} = ctx.RequestAborted;");
        return false;
    }

    private static bool EmitStreamBinding(StringBuilder code, string paramName)
    {
        code.AppendLine($"            var {paramName} = ctx.Request.Body;");
        return false;
    }

    private static bool EmitPipeReaderBinding(StringBuilder code, string paramName)
    {
        code.AppendLine($"            var {paramName} = ctx.Request.BodyReader;");
        return false;
    }

    private static bool EmitFormFilesBinding(StringBuilder code, string paramName)
    {
        code.AppendLine($"            var {paramName} = form.Files;");
        return false;
    }

    private static bool EmitFormCollectionBinding(StringBuilder code, string paramName)
    {
        code.AppendLine($"            var {paramName} = form;");
        return false;
    }

    private static bool EmitFormFileBinding(StringBuilder code, in EndpointParameter param, string paramName,
        string bindFailFn, bool isAsync)
    {
        code.AppendLine($"            var {paramName} = form.Files.GetFile(\"{param.KeyName ?? param.Name}\");");
        if (param.IsNullable) return false;

        code.AppendLine(
            $"            if ({paramName} is null) {FormatInlineBindFail(bindFailFn, param.Name, "is required", isAsync)}");
        return true;
    }

    private static bool EmitRouteBinding(StringBuilder code, in EndpointParameter param, string paramName,
        string bindFailFn, bool isAsync)
    {
        var routeName = param.KeyName ?? param.Name;
        if (!param.IsNullable && !param.HasDefaultValue)
        {
            code.AppendLine(
                param.TypeFqn.IsStringType()
                    ? $"            if (!TryGetRouteValue(ctx, \"{routeName}\", out var {paramName})) {FormatInlineBindFail(bindFailFn, param.Name, "is missing from route", isAsync)}"
                    : $"            if (!TryGetRouteValue(ctx, \"{routeName}\", out var {paramName}Raw) || !{GetTryParseExpression(param.TypeFqn, paramName + "Raw", paramName, param.CustomBinding, param.IsEnum)}) {FormatInlineBindFail(bindFailFn, param.Name, "has invalid format", isAsync)}");
            return true;
        }

        var usesBindFail = false;
        var declType = param.TypeFqn.EndsWithOrdinal("?") ? param.TypeFqn : param.TypeFqn + "?";
        code.AppendLine($"            {declType} {paramName};");
        code.AppendLine($"            if (!TryGetRouteValue(ctx, \"{routeName}\", out var {paramName}Raw))");
        code.AppendLine("            {");
        code.AppendLine(param.HasDefaultValue
            ? $"                {paramName} = {param.DefaultValueLiteral ?? "default"};"
            : $"                {paramName} = default;");
        code.AppendLine("            }");
        code.AppendLine("            else");
        code.AppendLine("            {");
        if (param.TypeFqn.IsStringType())
        {
            code.AppendLine($"                {paramName} = {paramName}Raw;");
        }
        else
        {
            usesBindFail = true;
            code.AppendLine(
                $"                if (!{GetTryParseExpression(param.TypeFqn, paramName + "Raw", paramName + "Temp", param.CustomBinding, param.IsEnum)}) {FormatInlineBindFail(bindFailFn, param.Name, "has invalid format", isAsync)}");
            code.AppendLine($"                {paramName} = {paramName}Temp;");
        }

        code.AppendLine("            }");
        return usesBindFail;
    }

    private static string FormatInlineBindFail(string bindFailFn, string paramName, string reason, bool isAsync)
    {
        return isAsync
            ? $"{{ await {bindFailFn}(\"{paramName}\", \"{reason}\").ExecuteAsync(ctx); return; }}"
            : $"return {bindFailFn}(\"{paramName}\", \"{reason}\").ExecuteAsync(ctx);";
    }

    private static void AppendBlockBindFail(StringBuilder code, string indent, string bindFailFn, string paramName,
        string reason, bool isAsync)
    {
        if (isAsync)
        {
            code.AppendLine($"{indent}await {bindFailFn}(\"{paramName}\", \"{reason}\").ExecuteAsync(ctx);");
            code.AppendLine($"{indent}return;");
        }
        else
        {
            code.AppendLine($"{indent}return {bindFailFn}(\"{paramName}\", \"{reason}\").ExecuteAsync(ctx);");
        }
    }
}
