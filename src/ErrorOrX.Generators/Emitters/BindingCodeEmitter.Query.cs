namespace ErrorOr.Generators.Emitters;

/// <summary>
///     Query and Header binding emission. Both sources share the same scalar/collection branching
///     and the same nullable-vs-required emission shape; only the source-extraction call differs
///     (<c>TryGetQueryValue</c> / <c>ctx.Request.Query["..."]</c> vs <c>ctx.Request.Headers.TryGetValue</c>).
///     Also hosts <see cref="EmitBindAsyncBinding" /> since it's a query-bound custom hook.
/// </summary>
internal static partial class BindingCodeEmitter
{
    private static bool EmitQueryBinding(StringBuilder code, in EndpointParameter param, string paramName,
        string bindFailFn, bool isAsync)
    {
        if (param.CustomBinding is CustomBindingMethod.BindAsync or CustomBindingMethod.BindAsyncWithParam)
            return EmitBindAsyncBinding(code, in param, paramName, bindFailFn);

        var queryKey = param.KeyName ?? param.Name;
        return param is { IsCollection: true, CollectionItemTypeFqn: { } itemType }
            ? EmitCollectionQueryBinding(code, in param, paramName, queryKey, itemType, bindFailFn, isAsync)
            : EmitScalarQueryBinding(code, in param, paramName, queryKey, bindFailFn, isAsync);
    }

    private static bool EmitBindAsyncBinding(StringBuilder code, in EndpointParameter param, string paramName,
        string bindFailFn)
    {
        var baseType = param.TypeFqn.TrimEnd('?');
        code.AppendLine($"            var {paramName} = await {baseType}.BindAsync(ctx);");
        if (param.IsNullable) return false;

        code.AppendLine(
            $"            if ({paramName} is null) {{ await {bindFailFn}(\"{param.Name}\", \"binding failed\").ExecuteAsync(ctx); return; }}");
        return true;
    }

    private static bool EmitCollectionQueryBinding(StringBuilder code, in EndpointParameter param, string paramName,
        string queryKey, string itemType, string bindFailFn, bool isAsync)
    {
        code.AppendLine($"            var {paramName}Raw = ctx.Request.Query[\"{queryKey}\"];");
        code.AppendLine($"            var {paramName}List = new {WellKnownTypes.Fqn.List}<{itemType}>();");
        code.AppendLine($"            foreach (var item in {paramName}Raw)");
        code.AppendLine("            {");

        var usesBindFail = false;
        if (itemType.IsStringType())
        {
            code.Append("                if (item is { Length: > 0 } validItem) ").Append(paramName).AppendLine("List.Add(validItem);");
        }
        else
        {
            usesBindFail = true;
            code.AppendLine(
                $"                if ({GetTryParseExpression(itemType, "item", "parsedItem", isEnum: param.IsCollectionItemEnum)}) {paramName}List.Add(parsedItem);");
            code.AppendLine(
                $"                else if (!string.IsNullOrEmpty(item)) {FormatInlineBindFail(bindFailFn, param.Name, "has invalid item format", isAsync)}");
        }

        code.AppendLine("            }");
        var assignment = FormatCollectionAssignment(param.TypeFqn, itemType, $"{paramName}List");
        code.AppendLine($"            var {paramName} = {assignment};");
        return usesBindFail;
    }

    private static bool EmitScalarQueryBinding(StringBuilder code, in EndpointParameter param, string paramName,
        string queryKey, string bindFailFn, bool isAsync)
    {
        var usesBindFail = false;
        var declType = param.TypeFqn.EndsWithOrdinal("?") ? param.TypeFqn : param.TypeFqn + "?";
        code.AppendLine($"            {declType} {paramName};");
        code.AppendLine($"            if (!TryGetQueryValue(ctx, \"{queryKey}\", out var {paramName}Raw))");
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
            usesBindFail = true;
            AppendBlockBindFail(code, "                ", bindFailFn, param.Name, "is required", isAsync);
        }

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

    private static bool EmitHeaderBinding(StringBuilder code, in EndpointParameter param, string paramName,
        string bindFailFn, bool isAsync)
    {
        var key = param.KeyName ?? param.Name;
        var usesBindFail = false;

        if (param is { IsCollection: true, CollectionItemTypeFqn: { } itemType })
        {
            code.AppendLine($"            {param.TypeFqn} {paramName};");
            code.AppendLine(
                $"            if (!ctx.Request.Headers.TryGetValue(\"{key}\", out var {paramName}Raw) || {paramName}Raw.Count is 0)");
            code.AppendLine("            {");
            if (param.HasDefaultValue)
            {
                code.AppendLine($"                {paramName} = {param.DefaultValueLiteral ?? "default!"};");
            }
            else if (param.IsNullable)
            {
                code.AppendLine($"                {paramName} = default;");
            }
            else
            {
                usesBindFail = true;
                AppendBlockBindFail(code, "                ", bindFailFn, param.Name, "is required", isAsync);
            }

            code.AppendLine("            }");
            code.AppendLine("            else");
            code.AppendLine("            {");
            code.AppendLine($"                var {paramName}List = new {WellKnownTypes.Fqn.List}<{itemType}>();");
            code.AppendLine($"                foreach (var item in {paramName}Raw)");
            code.AppendLine("                {");
            if (itemType.IsStringType())
            {
                // Empty header values are dropped (BCL convention for HTTP collections); non-empty
                // strings always succeed because the type IS string. No failure mode for strings.
                code.Append("                    if (item is { Length: > 0 } validItem) ").Append(paramName).AppendLine("List.Add(validItem);");
            }
            else
            {
                // Mirror EmitCollectionQueryBinding (line 52-55) — silently dropping non-empty
                // unparseable header items hid bad input. Non-empty + unparseable → BindFail.
                // Empty items still drop (BCL convention, same as query).
                usesBindFail = true;
                code.AppendLine(
                    $"                    if ({GetTryParseExpression(itemType, "item", "parsedItem", isEnum: param.IsCollectionItemEnum)}) {paramName}List.Add(parsedItem);");
                code.AppendLine(
                    $"                    else if (!string.IsNullOrEmpty(item)) {FormatInlineBindFail(bindFailFn, param.Name, "has invalid item format", isAsync)}");
            }
            code.AppendLine("                }");
            var assignment = FormatCollectionAssignment(param.TypeFqn, itemType, $"{paramName}List");
            code.AppendLine($"                {paramName} = {assignment};");
        }
        else
        {
            var declType = param.TypeFqn.EndsWithOrdinal("?") ? param.TypeFqn : param.TypeFqn + "?";
            code.AppendLine($"            {declType} {paramName};");
            code.AppendLine(
                $"            if (!ctx.Request.Headers.TryGetValue(\"{key}\", out var {paramName}Raw) || {paramName}Raw.Count is 0)");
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
                usesBindFail = true;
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
                usesBindFail = true;
                code.AppendLine(
                    $"                if (!{GetTryParseExpression(param.TypeFqn, paramName + "Raw.ToString()", paramName + "Temp", param.CustomBinding, param.IsEnum)}) {FormatInlineBindFail(bindFailFn, param.Name, "has invalid format", isAsync)}");
                code.AppendLine($"                {paramName} = {paramName}Temp;");
            }
        }

        code.AppendLine("            }");
        return usesBindFail;
    }
}
