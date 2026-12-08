using ErrorOr.Generators.Emitters;

namespace ErrorOr.Generators;

/// <summary>
///     Per-endpoint invoker emission. Generates a single AOT-safe <c>RequestDelegate</c>
///     (<c>Invoke_Ep{N}(HttpContext ctx)</c>) per endpoint that binds parameters, validates,
///     invokes the handler, checks the response against the typed <c>Results&lt;...&gt;</c> union,
///     and writes it via <c>ExecuteAsync(ctx)</c>. Synchronous endpoints avoid an async state machine
///     and return <c>ExecuteAsync(ctx)</c> directly.
/// </summary>
public sealed partial class ErrorOrEndpointGenerator
{
    private static void EmitInvoker(StringBuilder code, in EndpointDescriptor ep, int index,
        bool aotValidation)
    {
        var ctx = ComputeInvokerContext(in ep, index, aotValidation);
        var (bodyCode, usesBindFail) = EmitBodyCode(in ep, in ctx, aotValidation);

        EmitInvokerMethod(code, bodyCode, in ctx, usesBindFail);
    }

    /// <summary>
    ///     True when AOT-safe validation applies to this endpoint — the consumer references
    ///     Microsoft.Extensions.Validation (<paramref name="aotValidation" />) AND at least one parameter
    ///     has a source-generated <c>ValidatableTypeInfo</c> (a type with validatable properties).
    ///     Such a parameter is validated via the async <c>ValidatableTypeInfo.ValidateAsync</c>, which
    ///     forces the invoker method to be async.
    /// </summary>
    private static bool UsesAotValidation(in EndpointDescriptor ep, bool aotValidation)
    {
        if (!aotValidation) return false;

        foreach (var p in ep.EnumerateAllParameters())
            if (p is { RequiresValidation: true, ValidatableProperties.IsDefaultOrEmpty: false })
                return true;

        return false;
    }

    private static InvokerContext ComputeInvokerContext(
        in EndpointDescriptor ep,
        int index,
        bool aotValidation)
    {
        var successInfo = ResultsUnionTypeBuilder.GetSuccessResponseInfo(
            ep.SuccessTypeFqn, ep.SuccessKind, ep.IsAcceptedResponse);

        var hasFormBinding = ep.HasFormParams;
        var hasBodyBinding = ep.HasBodyOrFormBinding;

        var unionResult = ResultsUnionTypeBuilder.ComputeReturnType(
            ep.SuccessTypeFqn, ep.SuccessKind,
            ep.ErrorInference.InferredErrorTypeNames, ep.ErrorInference.InferredCustomErrors,
            ep.ErrorInference.DeclaredProducesErrors, hasBodyBinding,
            ep.IsAcceptedResponse, ep.Middleware, ep.HasParameterValidation);

        var resultTypeFqn = ep.Sse.IsSse ? WellKnownTypes.Fqn.Result : unionResult.ReturnTypeFqn;
        var needsAwait = ep.IsAsync || hasBodyBinding || ep.HasBindAsyncParam || UsesAotValidation(in ep, aotValidation);

        return new InvokerContext(successInfo, unionResult, resultTypeFqn, hasFormBinding, hasBodyBinding, needsAwait,
            index);
    }

    private static (StringBuilder Code, bool UsesBindFail) EmitBodyCode(
        in EndpointDescriptor ep,
        in InvokerContext ctx,
        bool aotValidation)
    {
        var bodyCode = new StringBuilder();
        var usesBindFail = ctx.HasFormBinding;

        if (ctx.HasFormBinding) EmitFormContentTypeGuard(bodyCode);

        var args = new StringBuilder();
        var bclValidationParams = new List<(string ParamName, bool CanBeNull)>();
        var aotValidationParams = new List<(string ParamName, string TypeFqn, bool CanBeNull)>();
        for (var i = 0; i < ep.HandlerParameters.Length; i++)
        {
            var param = ep.HandlerParameters[i];
            var paramVar = $"p{i}";
            usesBindFail |= BindingCodeEmitter.EmitParameterBinding(bodyCode, in param, paramVar, "BindFail",
                ctx.NeedsAwait);
            if (i > 0) args.Append(", ");

            args.Append(BindingCodeEmitter.BuildArgumentExpression(in param, paramVar));

            CollectValidationTargets(in param, paramVar, aotValidation, bclValidationParams, aotValidationParams);
        }

        if (bclValidationParams.Count > 0)
            EmitBclValidation(bodyCode, bclValidationParams, ctx.ResultTypeFqn, ctx.NeedsAwait);

        if (aotValidationParams.Count > 0)
            EmitAotValidation(bodyCode, aotValidationParams, ctx.ResultTypeFqn);

        var awaitKeyword = ep.IsAsync ? "await " : "";
        bodyCode.Append("            var result = ").Append(awaitKeyword).Append(ep.HandlerContainingTypeFqn)
            .Append('.').Append(ep.HandlerMethodName).Append('(').Append(args).AppendLine(");");

        EmitErrorHandling(bodyCode, in ep, in ctx);

        return (bodyCode, usesBindFail);
    }

    /// <summary>
    ///     Emits a switch expression over the <c>ErrorOr&lt;TValue&gt;</c> union with one arm per case,
    ///     <c>Failure</c> and <c>Success&lt;TValue&gt;</c>, and a <c>null</c> arm for the empty
    ///     <c>default(ErrorOr&lt;TValue&gt;)</c> that throws, typed to <c>Results&lt;...&gt;</c> (or
    ///     <c>IResult</c> for SSE / fallback endpoints) so the compiler checks every response against the
    ///     declared union and checks exhaustiveness (CS8509).
    ///     A switch statement that names every case and <c>null</c> is not used: in an optimized build the SDK 11.0.100
    ///     compiler emits invalid IL for it (InvalidProgramException, measured 2026-12-07), the compiler issue
    ///     dotnet/roslyn 85809 that SDK 11.0.101 is expected to fix.
    /// </summary>
    private static void EmitErrorHandling(
        StringBuilder bodyCode,
        in EndpointDescriptor ep,
        in InvokerContext ctx)
    {
        var handlerFqn = $"{ep.HandlerContainingTypeFqn}.{ep.HandlerMethodName}";
        var successFactory = ep.Sse.IsSse
            ? $"{WellKnownTypes.Fqn.TypedResults.ServerSentEvents}(success.Value)"
            : GetSuccessFactoryWithLocation(in ep, ctx.SuccessInfo);
        var usesFailFunction = !ep.Sse.IsSse && ctx.UnionResult.CanUseUnion;
        var failureArm = usesFailFunction ? "Fail(failure)" : "ToProblem(failure.Errors)";

        bodyCode.AppendLine($"            {ctx.ResultTypeFqn} httpResult = result switch");
        bodyCode.AppendLine("            {");
        bodyCode.AppendLine($"                {WellKnownTypes.Fqn.Failure} failure => {failureArm},");
        bodyCode.AppendLine(
            $"                {WellKnownTypes.Fqn.SuccessCase}<{ep.SuccessTypeFqn}> success => {successFactory},");
        bodyCode.AppendLine("                null => throw new global::System.InvalidOperationException(");
        bodyCode.AppendLine(
            $"                    \"ErrorOrX: handler '{handlerFqn}' returned default(ErrorOr<T>), which holds neither a Success nor a Failure. \" +");
        bodyCode.AppendLine("                    \"Return a value, an Error, or a Success<T> or Failure case instead.\")");
        bodyCode.AppendLine("            };");
        bodyCode.AppendLine(ctx.NeedsAwait
            ? "            await httpResult.ExecuteAsync(ctx);"
            : "            return httpResult.ExecuteAsync(ctx);");

        if (!usesFailFunction) return;

        bodyCode.AppendLine();
        EmitUnionTypeErrorHandling(bodyCode, in ep, in ctx);
    }

    private static void EmitInvokerMethod(
        StringBuilder code,
        StringBuilder bodyCode,
        in InvokerContext ctx,
        bool usesBindFail)
    {
        code.AppendLine(
            ctx.NeedsAwait
                ? $"        private static async Task {ctx.MethodName}(HttpContext ctx)"
                : $"        private static Task {ctx.MethodName}(HttpContext ctx)");

        code.AppendLine("        {");

        if (usesBindFail)
            EmitBindFailHelper(code, ctx.ResultTypeFqn, ctx.UnionResult.UsesValidationProblemFor400);

        if (ctx.HasBodyBinding) EmitBindFail415Helper(code, ctx.ResultTypeFqn);

        code.Append(bodyCode);
        code.AppendLine("        }");
        code.AppendLine();
    }

    private static void CollectValidationTargets(
        in EndpointParameter param,
        string varName,
        bool aotValidation,
        List<(string ParamName, bool CanBeNull)> bclValidationParams,
        List<(string ParamName, string TypeFqn, bool CanBeNull)> aotValidationParams)
    {
        if (param.RequiresValidation)
        {
            var canBeNull = param.IsNullable ||
                            (param.Source == ParameterSource.Body &&
                             (param.EmptyBodyBehavior == EmptyBodyBehavior.Allow || param.HasDefaultValue));

            // AOT-safe path when the consumer references Microsoft.Extensions.Validation AND a
            // source-generated ValidatableTypeInfo exists for this type (validatable properties).
            // Otherwise fall back to reflection-based Validator.TryValidateObject (EOE034 territory).
            if (aotValidation && !param.ValidatableProperties.IsDefaultOrEmpty)
                aotValidationParams.Add((varName, param.NonNullTypeFqn, canBeNull));
            else
                bclValidationParams.Add((varName, canBeNull));
        }

        if (param.Source == ParameterSource.Form && !param.Children.IsDefaultOrEmpty)
        {
            for (var i = 0; i < param.Children.Length; i++)
            {
                var child = param.Children[i];
                CollectValidationTargets(in child, $"{varName}_f{i}", aotValidation, bclValidationParams,
                    aotValidationParams);
            }

            return;
        }

        if (param.Source != ParameterSource.AsParameters) return;

        for (var i = 0; i < param.Children.Length; i++)
        {
            var child = param.Children[i];
            CollectValidationTargets(in child, $"{varName}_c{i}", aotValidation, bclValidationParams,
                aotValidationParams);
        }

        if (param.InitProperties.IsDefaultOrEmpty) return;

        for (var i = 0; i < param.InitProperties.Length; i++)
        {
            var prop = param.InitProperties[i];
            CollectValidationTargets(in prop, $"{varName}_p{i}", aotValidation, bclValidationParams,
                aotValidationParams);
        }
    }

    /// <summary>
    ///     Emits BCL validation calls for parameters that have ValidationAttribute or implement IValidatableObject.
    ///     Uses System.ComponentModel.DataAnnotations.Validator.TryValidateObject for validation.
    /// </summary>
    private static void EmitBclValidation(StringBuilder code, List<(string ParamName, bool CanBeNull)> validationParams,
        string resultTypeFqn, bool isAsync)
    {
        code.AppendLine();
        code.AppendLine("            // BCL Validation");

        foreach (var (paramName, canBeNull) in validationParams)
        {
            var indent = canBeNull ? "                " : "            ";
            var inner = canBeNull ? "                    " : "                ";
            var dictIndent = canBeNull ? 20 : 16;

            if (canBeNull)
            {
                code.AppendLine($"            if ({paramName} is not null)");
                code.AppendLine("            {");
            }

            code.AppendLine(
                $"{indent}var {paramName}ValidationResults = new {WellKnownTypes.Fqn.List}<{WellKnownTypes.Fqn.ValidationResult}>();");
            code.AppendLine(
                $"{indent}if (!{WellKnownTypes.Fqn.Validator}.TryValidateObject({paramName}!, new {WellKnownTypes.Fqn.ValidationContext}({paramName}!), {paramName}ValidationResults, validateAllProperties: true))");
            code.AppendLine($"{indent}{{");
            BindingCodeEmitter.EmitValidationDictBuilder(
                code, dictIndent, "validationDict", $"{paramName}ValidationResults", "vr",
                "key", "vr.ErrorMessage ?? \"\"",
                keyVarDecl: "var key = vr.MemberNames.FirstOrDefault() ?? \"\";");

            code.AppendLine(
                $"{inner}{resultTypeFqn} validationResult = {WellKnownTypes.Fqn.TypedResults.ValidationProblem}(validationDict);");
            if (isAsync)
            {
                code.AppendLine($"{inner}await validationResult.ExecuteAsync(ctx);");
                code.AppendLine($"{inner}return;");
            }
            else
            {
                code.AppendLine($"{inner}return validationResult.ExecuteAsync(ctx);");
            }

            code.AppendLine($"{indent}}}");
            if (canBeNull) code.AppendLine("            }");
        }

        code.AppendLine();
    }

    /// <summary>
    ///     Emits AOT-safe validation using the source-generated <c>ValidatableTypeInfo</c>
    ///     (Microsoft.Extensions.Validation) — no reflection, so EOE034 does not apply. The generated
    ///     <c>{type}_TypeInfo.Instance.ValidateAsync</c> walks the source-generated property metadata and
    ///     collects errors into <c>ValidateContext.ValidationErrors</c>. Always async (the invoker method is
    ///     forced async via <see cref="UsesAotValidation" />).
    /// </summary>
    private static void EmitAotValidation(StringBuilder code,
        List<(string ParamName, string TypeFqn, bool CanBeNull)> validationParams,
        string resultTypeFqn)
    {
        code.AppendLine();
        code.AppendLine(
            "            // AOT-safe validation (Microsoft.Extensions.Validation, source-generated, no reflection)");

        foreach (var (paramName, typeFqn, canBeNull) in validationParams)
        {
            var safeId = typeFqn.SanitizeIdentifier();
            var indent = canBeNull ? "                " : "            ";
            var inner = canBeNull ? "                    " : "                ";
            var deep = canBeNull ? "                        " : "                    ";

            if (canBeNull)
            {
                code.AppendLine($"            if ({paramName} is not null)");
                code.AppendLine("            {");
            }

            code.AppendLine($"{indent}var {paramName}ValidateContext = new {WellKnownTypes.Fqn.ValidateContext}");
            code.AppendLine($"{indent}{{");
            code.AppendLine($"{inner}ServiceProvider = ctx.RequestServices,");
            code.AppendLine(
                $"{inner}ValidationOptions = ctx.RequestServices.GetRequiredService<{WellKnownTypes.Fqn.IOptions}<{WellKnownTypes.Fqn.ValidationOptions}>>().Value");
            code.AppendLine($"{indent}}};");
            code.AppendLine(
                $"{indent}await {WellKnownTypes.Fqn.GeneratedValidatableInfoNamespace}.{safeId}_TypeInfo.Instance.ValidateAsync({paramName}!, {paramName}ValidateContext, ctx.RequestAborted);");
            code.AppendLine($"{indent}if ({paramName}ValidateContext.ValidationErrors is {{ Count: > 0 }} {paramName}RawErrors)");
            code.AppendLine($"{indent}{{");
            code.AppendLine(
                $"{inner}var {paramName}Errors = new {WellKnownTypes.Fqn.Dictionary}<string, string[]>({paramName}RawErrors.Count);");
            code.AppendLine($"{inner}foreach (var {paramName}Entry in {paramName}RawErrors)");
            code.AppendLine($"{inner}{{");
            code.AppendLine($"{deep}var {paramName}List = {paramName}Entry.Value;");
            code.AppendLine($"{deep}var {paramName}Messages = new string[{paramName}List.Count];");
            code.AppendLine($"{deep}for (var {paramName}Idx = 0; {paramName}Idx < {paramName}List.Count; {paramName}Idx++)");
            code.AppendLine($"{deep}    {paramName}Messages[{paramName}Idx] = {paramName}List[{paramName}Idx].ErrorMessage;");
            code.AppendLine($"{deep}{paramName}Errors[{paramName}Entry.Key] = {paramName}Messages;");
            code.AppendLine($"{inner}}}");
            code.AppendLine(
                $"{inner}{resultTypeFqn} validationResult = {WellKnownTypes.Fqn.TypedResults.ValidationProblem}({paramName}Errors);");
            code.AppendLine($"{inner}await validationResult.ExecuteAsync(ctx);");
            code.AppendLine($"{inner}return;");
            code.AppendLine($"{indent}}}");
            if (canBeNull) code.AppendLine("            }");
        }

        code.AppendLine();
    }

    private static void EmitBindFailHelper(StringBuilder code, string returnTypeFqn, bool useValidationProblem)
    {
        if (useValidationProblem)
        {
            // Use ValidationProblem to match the Results<..., ValidationProblem, ...> union type
            code.AppendLine($"            static {returnTypeFqn} BindFail(string param, string reason)");
            code.AppendLine(
                $"                => {WellKnownTypes.Fqn.TypedResults.ValidationProblem}(new {WellKnownTypes.Fqn.Dictionary}<string, string[]> {{ [param] = [reason] }});");
        }
        else
        {
            // Use BadRequest<ProblemDetails> to match the Results<..., BadRequest<ProblemDetails>, ...> union type
            code.AppendLine(
                $"            static {WellKnownTypes.Fqn.ProblemDetails} CreateBindProblem(string param, string reason) => new()");
            code.AppendLine("            {");
            code.AppendLine("                Title = \"Bad Request\",");
            code.AppendLine("                Detail = $\"Parameter '{param}' {reason}.\",");
            code.AppendLine("                Status = 400,");
            code.AppendLine($"                Type = \"{WellKnownTypes.Constants.HttpStatusesBaseUrl}400\",");
            code.AppendLine("            };");
            code.AppendLine();

            code.AppendLine($"            static {returnTypeFqn} BindFail(string param, string reason)");
            code.AppendLine(
                $"                => {WellKnownTypes.Fqn.TypedResults.BadRequest}(CreateBindProblem(param, reason));");
        }

        code.AppendLine();
    }

    private static void EmitBindFail415Helper(StringBuilder code, string returnTypeFqn)
    {
        code.AppendLine($"            static {returnTypeFqn} BindFail415()");
        code.AppendLine($"                => {WellKnownTypes.Fqn.TypedResults.StatusCode}(415);");
        code.AppendLine();
    }

    private static void EmitFormContentTypeGuard(StringBuilder code)
    {
        code.AppendLine(
            "            if (!ctx.Request.HasFormContentType) { await BindFail415().ExecuteAsync(ctx); return; }");
        code.AppendLine("            var form = await ctx.Request.ReadFormAsync(ctx.RequestAborted);");
        code.AppendLine();
    }

    /// <summary>
    ///     Context for invoker emission, holding precomputed values for a single endpoint.
    /// </summary>
    private readonly record struct InvokerContext(
        SuccessResponseInfo SuccessInfo,
        UnionTypeResult UnionResult,
        string ResultTypeFqn,
        bool HasFormBinding,
        bool HasBodyBinding,
        bool NeedsAwait,
        int Index)
    {
        public string MethodName => $"Invoke_Ep{Index}";
    }
}
