namespace ErrorOr.Generators.Emitters;

/// <summary>
///     Request-body binding emission: JSON body (with empty-body Allow/Disallow split),
///     <c>multipart/form-data</c> field binding, and <c>[AsParameters]</c> constructor expansion.
///     All three consume something from <c>ctx.Request</c> and produce either a parsed DTO or a
///     <c>BindFail</c> short-circuit.
/// </summary>
internal static partial class BindingCodeEmitter
{
    private static bool EmitBodyBinding(StringBuilder code, in EndpointParameter param, string paramName,
        string bindFailFn)
    {
        // Determine effective behavior: explicit > nullability/default-based default
        var effectiveBehavior = param.EmptyBodyBehavior;
        if (effectiveBehavior == EmptyBodyBehavior.Default)
            effectiveBehavior = param.IsNullable || param.HasDefaultValue
                ? EmptyBodyBehavior.Allow
                : EmptyBodyBehavior.Disallow;

        return effectiveBehavior switch
        {
            EmptyBodyBehavior.Allow => EmitBodyBindingAllow(code, in param, paramName, bindFailFn),
            _ => EmitBodyBindingDisallow(code, in param, paramName, bindFailFn)
        };
    }

    private static bool EmitBodyBindingAllow(StringBuilder code, in EndpointParameter param, string paramName,
        string bindFailFn)
    {
        var nonNullFqn = param.TypeFqn.TrimEnd('?');
        var declType = param.TypeFqn.EndsWithOrdinal("?") ? param.TypeFqn : param.TypeFqn + "?";
        var fallback = param.HasDefaultValue && param.DefaultValueLiteral is not null
            ? param.DefaultValueLiteral
            : param.IsNonNullableValueType
                ? $"default({nonNullFqn})"
                : "default";

        // Allow empty bodies — check ContentLength == 0 or server body-detection feature (never reject chunked/HTTP2
        // requests where ContentLength is null but CanHaveBody is true, such as HttpClient.PostAsJsonAsync).
        code.AppendLine($"            {declType} {paramName};");
        code.AppendLine("            if (HasEmptyRequestBody(ctx))");
        code.AppendLine("            {");
        code.AppendLine($"                {paramName} = {fallback};");
        code.AppendLine("            }");
        code.AppendLine("            else");
        code.AppendLine("            {");
        code.AppendLine("                if (!ctx.Request.HasJsonContentType()) { await BindFail415().ExecuteAsync(ctx); return; }");
        code.AppendLine("                try");
        code.AppendLine("                {");
        code.AppendLine(
            $"                    {paramName} = await ctx.Request.ReadFromJsonAsync<{nonNullFqn}>(cancellationToken: ctx.RequestAborted);");
        code.AppendLine("                }");
        code.AppendLine($"                catch ({WellKnownTypes.Fqn.JsonException})");
        code.AppendLine("                {");
        code.AppendLine($"                    await {bindFailFn}(\"{param.Name}\", \"has invalid JSON format\").ExecuteAsync(ctx);");
        code.AppendLine("                    return;");
        code.AppendLine("                }");
        code.AppendLine("            }");
        return true;
    }

    private static bool EmitBodyBindingDisallow(StringBuilder code, in EndpointParameter param, string paramName,
        string bindFailFn)
    {
        var nonNullFqn = param.TypeFqn.TrimEnd('?');
        var declType = param.TypeFqn.EndsWithOrdinal("?") ? param.TypeFqn : param.TypeFqn + "?";

        // Disallow empty bodies — reject with 400 when empty, while allowing chunked/HTTP2 bodies where
        // ContentLength is null and IHttpRequestBodyDetectionFeature.CanHaveBody is true.
        code.AppendLine($"            if (HasEmptyRequestBody(ctx)) {{ await {bindFailFn}(\"{param.Name}\", \"is required\").ExecuteAsync(ctx); return; }}");
        code.AppendLine("            if (!ctx.Request.HasJsonContentType()) { await BindFail415().ExecuteAsync(ctx); return; }");
        code.AppendLine($"            {declType} {paramName};");
        code.AppendLine("            try");
        code.AppendLine("            {");
        code.AppendLine(
            $"                {paramName} = await ctx.Request.ReadFromJsonAsync<{nonNullFqn}>(cancellationToken: ctx.RequestAborted);");
        code.AppendLine("            }");
        code.AppendLine($"            catch ({WellKnownTypes.Fqn.JsonException})");
        code.AppendLine("            {");
        code.AppendLine($"                await {bindFailFn}(\"{param.Name}\", \"has invalid JSON format\").ExecuteAsync(ctx);");
        code.AppendLine("                return;");
        code.AppendLine("            }");
        code.AppendLine(
            $"            if ({paramName} is null) {{ await {bindFailFn}(\"{param.Name}\", \"is required\").ExecuteAsync(ctx); return; }}");
        return true;
    }

    private static bool EmitFormBinding(StringBuilder code, in EndpointParameter param, string paramName,
        string bindFailFn, bool isAsync)
    {
        if (!param.Children.IsDefaultOrEmpty)
        {
            var usesBindFail = false;
            var childArgs = new List<string>(param.Children.Length);
            for (var i = 0; i < param.Children.Length; i++)
            {
                var child = param.Children[i];
                var childVar = $"{paramName}_f{i}";
                usesBindFail |= EmitParameterBinding(code, in child, childVar, bindFailFn, isAsync);
                childArgs.Add(BuildArgumentExpression(in child, childVar));
            }

            code.AppendLine($"            var {paramName} = new {param.TypeFqn}({string.Join(", ", childArgs)});");
            return usesBindFail;
        }

        if (param is { IsCollection: true, CollectionItemTypeFqn: { } itemType })
        {
            var fieldNameCol = param.KeyName ?? param.Name;
            var usesBindFailCol = false;
            code.AppendLine($"            var {paramName}Raw = form[\"{fieldNameCol}\"];");
            code.AppendLine($"            var {paramName}List = new {WellKnownTypes.Fqn.List}<{itemType}>();");
            code.AppendLine($"            foreach (var item in {paramName}Raw)");
            code.AppendLine("            {");
            if (itemType.IsStringType())
            {
                code.Append("                if (item is { Length: > 0 } validItem) ").Append(paramName).AppendLine("List.Add(validItem);");
            }
            else
            {
                usesBindFailCol = true;
                code.AppendLine(
                    $"                if ({GetTryParseExpression(itemType, "item", "parsedItem", isEnum: param.IsCollectionItemEnum)}) {paramName}List.Add(parsedItem);");
                code.AppendLine(
                    $"                else if (!string.IsNullOrEmpty(item)) {FormatInlineBindFail(bindFailFn, param.Name, "has invalid item format", isAsync)}");
            }

            code.AppendLine("            }");
            var assignment = FormatCollectionAssignment(param.TypeFqn, itemType, $"{paramName}List");
            code.AppendLine($"            var {paramName} = {assignment};");
            return usesBindFailCol;
        }

        var usesBindFailScalar = false;
        var fieldName = param.KeyName ?? param.Name;
        var declType = param.IsNullable && !param.TypeFqn.EndsWithOrdinal("?") ? param.TypeFqn + "?" : param.TypeFqn;
        code.AppendLine($"            {declType} {paramName};");
        code.AppendLine(
            $"            if (!form.TryGetValue(\"{fieldName}\", out var {paramName}Raw) || {paramName}Raw.Count is 0)");
        code.AppendLine("            {");
        if (param.HasDefaultValue)
        {
            code.AppendLine($"                {paramName} = {param.DefaultValueLiteral ?? "default"};");
        }
        else if (param.IsNullable)
        {
            code.AppendLine($"                {paramName} = default;");
        }
        else
        {
            usesBindFailScalar = true;
            AppendBlockBindFail(code, "                ", bindFailFn, param.Name, "is required", isAsync);
        }

        code.AppendLine("            }");
        code.AppendLine("            else");
        code.AppendLine("            {");
        if (param.TypeFqn.IsStringType())
        {
            code.AppendLine($"                {paramName} = {paramName}Raw.ToString();");
        }
        else
        {
            usesBindFailScalar = true;
            code.AppendLine(
                $"                if (!{GetTryParseExpression(param.TypeFqn, paramName + "Raw.ToString()", paramName + "Temp", param.CustomBinding, param.IsEnum)}) {FormatInlineBindFail(bindFailFn, param.Name, "has invalid format", isAsync)}");
            code.AppendLine($"                {paramName} = {paramName}Temp;");
        }

        code.AppendLine("            }");
        return usesBindFailScalar;
    }

    private static bool EmitAsParametersBinding(StringBuilder code, in EndpointParameter param, string paramName,
        string bindFailFn, bool isAsync)
    {
        var usesBindFail = false;
        var childVars = new List<string>();
        for (var i = 0; i < param.Children.Length; i++)
        {
            var child = param.Children[i];
            var childVarName = $"{paramName}_c{i}";
            usesBindFail |= EmitParameterBinding(code, in child, childVarName, bindFailFn, isAsync);
            childVars.Add(BuildArgumentExpression(in child, childVarName));
        }

        // Properties (non-constructor) bind into an object initializer: new T(ctorArgs) { Prop = value, ... }.
        var initAssignments = new List<string>();
        if (!param.InitProperties.IsDefaultOrEmpty)
        {
            for (var i = 0; i < param.InitProperties.Length; i++)
            {
                var prop = param.InitProperties[i];
                var propVarName = $"{paramName}_p{i}";
                usesBindFail |= EmitParameterBinding(code, in prop, propVarName, bindFailFn, isAsync);
                initAssignments.Add($"{prop.Name} = {BuildArgumentExpression(in prop, propVarName)}");
            }
        }

        var initializer = initAssignments.Count > 0
            ? " { " + string.Join(", ", initAssignments) + " }"
            : "";
        code.AppendLine(
            $"            var {paramName} = new {param.TypeFqn}({string.Join(", ", childVars)}){initializer};");
        return usesBindFail;
    }
}
