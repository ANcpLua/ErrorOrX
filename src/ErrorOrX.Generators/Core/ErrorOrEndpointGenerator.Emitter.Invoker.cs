using ErrorOr.Generators.Emitters;

namespace ErrorOr.Generators;

/// <summary>
///     Per-endpoint invoker emission. Generates the two-method AOT-safe pattern:
///     <list type="number">
///         <item>
///             <c>Invoke_Ep{N}</c> — the <c>RequestDelegate</c> the endpoint is mapped with; it writes the core's
///             typed result with <c>IResult.ExecuteAsync</c>.
///         </item>
///         <item>
///             <c>Invoke_Ep{N}_Core</c> — binding, validation and dispatch, returning the typed
///             <c>Results&lt;...&gt;</c> union so the compiler checks every result against the declared responses.
///         </item>
///     </list>
///     Also emits the bind-failure helpers (<c>BindFail</c>, <c>BindFail415</c>) and the
///     DataAnnotations validation block before the handler call.
/// </summary>
public sealed partial class ErrorOrEndpointGenerator
{
    private static void EmitInvoker(StringBuilder code, in EndpointDescriptor ep, int index, int maxArity,
        bool aotValidation)
    {
        var ctx = ComputeInvokerContext(in ep, index, maxArity, aotValidation);
        var (bodyCode, usesBindFail) = EmitBodyCode(in ep, in ctx, aotValidation);

        EmitWrapperMethod(code, in ctx);
        EmitCoreMethod(code, bodyCode, in ctx, usesBindFail);
    }

    /// <summary>
    ///     True when AOT-safe validation applies to this endpoint — the consumer references
    ///     Microsoft.Extensions.Validation (<paramref name="aotValidation" />) AND at least one parameter
    ///     has a source-generated <c>ValidatableTypeInfo</c> (a type with validatable properties).
    ///     Such a parameter is validated via the async <c>ValidatableTypeInfo.ValidateAsync</c>, which
    ///     forces the core method to be async.
    /// </summary>
    private static bool UsesAotValidation(in EndpointDescriptor ep, bool aotValidation)
    {
        if (!aotValidation) return false;

        foreach (var p in ep.HandlerParameters.AsImmutableArray())
            if (p is { RequiresValidation: true, ValidatableProperties.IsDefaultOrEmpty: false })
                return true;

        return false;
    }

    private static InvokerContext ComputeInvokerContext(
        in EndpointDescriptor ep,
        int index,
        int maxArity,
        bool aotValidation)
    {
        var successInfo = ResultsUnionTypeBuilder.GetSuccessResponseInfo(
            ep.SuccessTypeFqn, ep.SuccessKind, ep.IsAcceptedResponse);

        var hasFormBinding = ep.HasFormParams;
        var hasBodyBinding = ep.HasBodyOrFormBinding;

        var unionResult = ResultsUnionTypeBuilder.ComputeReturnType(
            ep.SuccessTypeFqn, ep.SuccessKind,
            ep.ErrorInference.InferredErrorTypeNames, ep.ErrorInference.InferredCustomErrors,
            ep.ErrorInference.DeclaredProducesErrors, hasBodyBinding, maxArity,
            ep.IsAcceptedResponse, ep.Middleware, ep.HasParameterValidation);

        var needsAwait = ep.IsAsync || hasBodyBinding || ep.HasBindAsyncParam || UsesAotValidation(in ep, aotValidation);

        return new InvokerContext(successInfo, unionResult, hasFormBinding, hasBodyBinding, needsAwait, index);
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
        var bclValidationParams = new List<(int Index, string ParamName)>();
        var aotValidationParams = new List<(string ParamName, string TypeFqn)>();
        for (var i = 0; i < ep.HandlerParameters.Length; i++)
        {
            var param = ep.HandlerParameters[i];
            usesBindFail |= BindingCodeEmitter.EmitParameterBinding(bodyCode, in param, $"p{i}", "BindFail");
            if (i > 0) args.Append(", ");

            args.Append(BindingCodeEmitter.BuildArgumentExpression(in param, $"p{i}"));

            if (!param.RequiresValidation) continue;

            // AOT-safe path when the consumer references Microsoft.Extensions.Validation AND a
            // source-generated ValidatableTypeInfo exists for this type (validatable properties).
            // Otherwise fall back to reflection-based Validator.TryValidateObject (EOE034 territory).
            if (aotValidation && !param.ValidatableProperties.IsDefaultOrEmpty)
                aotValidationParams.Add(($"p{i}", param.TypeFqn));
            else
                bclValidationParams.Add((i, $"p{i}"));
        }

        if (bclValidationParams.Count > 0)
            EmitBclValidation(bodyCode, bclValidationParams, ctx.UnionResult.ReturnTypeFqn, ctx.NeedsAwait);

        if (aotValidationParams.Count > 0)
            EmitAotValidation(bodyCode, aotValidationParams);

        var awaitKeyword = ep.IsAsync ? "await " : "";
        bodyCode.Append("            var result = ").Append(awaitKeyword).Append(ep.HandlerContainingTypeFqn)
            .Append('.').Append(ep.HandlerMethodName).Append('(').Append(args).AppendLine(");");

        EmitErrorHandling(bodyCode, in ep, in ctx);

        return (bodyCode, usesBindFail);
    }

    /// <summary>
    ///     Emits <c>return result switch { ... };</c> over the <c>ErrorOr&lt;TValue&gt;</c> union with one arm per case,
    ///     <c>Failure</c> and <c>Success&lt;TValue&gt;</c>, and a <c>null</c> arm for the empty
    ///     <c>default(ErrorOr&lt;TValue&gt;)</c> that throws. The compiler checks the switch expression for
    ///     completeness (CS8509), so a case added to the union later is reported in the consumer's build.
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
        var failureArm = usesFailFunction ? "Fail(failure)" : ctx.WrapReturn("ToProblem(failure.Errors)");

        bodyCode.AppendLine("            return result switch");
        bodyCode.AppendLine("            {");
        bodyCode.AppendLine($"                {WellKnownTypes.Fqn.Failure} failure => {failureArm},");
        bodyCode.AppendLine(
            $"                {WellKnownTypes.Fqn.SuccessCase}<{ep.SuccessTypeFqn}> success => {ctx.WrapReturn(successFactory)},");
        bodyCode.AppendLine("                null => throw new global::System.InvalidOperationException(");
        bodyCode.AppendLine(
            $"                    \"ErrorOrX: handler '{handlerFqn}' returned default(ErrorOr<T>), which holds neither a Success nor a Failure. \" +");
        bodyCode.AppendLine("                    \"Return a value, an Error, or a Success<T> or Failure case instead.\")");
        bodyCode.AppendLine("            };");

        if (!usesFailFunction) return;

        bodyCode.AppendLine();
        EmitUnionTypeErrorHandling(bodyCode, in ep, in ctx);
    }

    /// <summary>
    ///     Emits the <c>RequestDelegate</c> the endpoint is mapped with: it awaits the typed result of the core method
    ///     and writes it with <c>IResult.ExecuteAsync</c>, which is what <c>RequestDelegateFactory</c> would do for a
    ///     <c>Task&lt;Results&lt;...&gt;&gt;</c> handler, without the factory's reflection.
    /// </summary>
    private static void EmitWrapperMethod(StringBuilder code, in InvokerContext ctx)
    {
        code.AppendLine($"        private static async Task {ctx.WrapperName}(HttpContext ctx)");
        code.AppendLine("        {");
        code.AppendLine($"            var result = await {ctx.CoreName}(ctx);");
        code.AppendLine("            await result.ExecuteAsync(ctx);");
        code.AppendLine("        }");
        code.AppendLine();
    }

    private static void EmitCoreMethod(
        StringBuilder code,
        StringBuilder bodyCode,
        in InvokerContext ctx,
        bool usesBindFail)
    {
        var returnType = ctx.UnionResult.ReturnTypeFqn;
        code.AppendLine(
            ctx.NeedsAwait
                ? $"        private static async Task<{returnType}> {ctx.CoreName}(HttpContext ctx)"
                : $"        private static Task<{returnType}> {ctx.CoreName}(HttpContext ctx)");

        code.AppendLine("        {");

        if (usesBindFail)
            EmitBindFailHelper(code, returnType, ctx.NeedsAwait, ctx.UnionResult.UsesValidationProblemFor400);

        if (ctx.HasBodyBinding) EmitBindFail415Helper(code, returnType, ctx.NeedsAwait);

        code.Append(bodyCode);
        code.AppendLine("        }");
        code.AppendLine();
    }

    /// <summary>
    ///     Emits BCL validation calls for parameters that have ValidationAttribute or implement IValidatableObject.
    ///     Uses System.ComponentModel.DataAnnotations.Validator.TryValidateObject for validation.
    /// </summary>
    private static void EmitBclValidation(StringBuilder code, List<(int Index, string ParamName)> validationParams,
        string returnTypeFqn, bool isAsync)
    {
        code.AppendLine();
        code.AppendLine("            // BCL Validation");

        foreach (var (_, paramName) in validationParams)
        {
            code.AppendLine(
                $"            var {paramName}ValidationResults = new {WellKnownTypes.Fqn.List}<{WellKnownTypes.Fqn.ValidationResult}>();");
            code.AppendLine(
                $"            if (!{WellKnownTypes.Fqn.Validator}.TryValidateObject({paramName}!, new {WellKnownTypes.Fqn.ValidationContext}({paramName}!), {paramName}ValidationResults, validateAllProperties: true))");
            code.AppendLine("            {");
            BindingCodeEmitter.EmitValidationDictBuilder(
                code, 16, "validationDict", $"{paramName}ValidationResults", "vr",
                "key", "vr.ErrorMessage ?? \"\"",
                keyVarDecl: "var key = vr.MemberNames.FirstOrDefault() ?? \"\";");

            var returnExpr = isAsync
                ? $"{WellKnownTypes.Fqn.TypedResults.ValidationProblem}(validationDict)"
                : $"Task.FromResult<{returnTypeFqn}>({WellKnownTypes.Fqn.TypedResults.ValidationProblem}(validationDict))";
            code.AppendLine($"                return {returnExpr};");
            code.AppendLine("            }");
        }

        code.AppendLine();
    }

    /// <summary>
    ///     Emits AOT-safe validation using the source-generated <c>ValidatableTypeInfo</c>
    ///     (Microsoft.Extensions.Validation) — no reflection, so EOE034 does not apply. The generated
    ///     <c>{type}_TypeInfo.Instance.ValidateAsync</c> walks the source-generated property metadata and
    ///     collects errors into <c>ValidateContext.ValidationErrors</c>. Always async (the core method is
    ///     forced async via <see cref="UsesAotValidation" />).
    /// </summary>
    private static void EmitAotValidation(StringBuilder code, List<(string ParamName, string TypeFqn)> validationParams)
    {
        code.AppendLine();
        code.AppendLine(
            "            // AOT-safe validation (Microsoft.Extensions.Validation, source-generated, no reflection)");

        foreach (var (paramName, typeFqn) in validationParams)
        {
            var safeId = typeFqn.SanitizeIdentifier();
            code.AppendLine($"            var {paramName}ValidateContext = new {WellKnownTypes.Fqn.ValidateContext}");
            code.AppendLine("            {");
            code.AppendLine("                ServiceProvider = ctx.RequestServices,");
            code.AppendLine(
                $"                ValidationOptions = ctx.RequestServices.GetRequiredService<{WellKnownTypes.Fqn.IOptions}<{WellKnownTypes.Fqn.ValidationOptions}>>().Value");
            code.AppendLine("            };");
            code.AppendLine(
                $"            await {WellKnownTypes.Fqn.GeneratedValidatableInfoNamespace}.{safeId}_TypeInfo.Instance.ValidateAsync({paramName}!, {paramName}ValidateContext, ctx.RequestAborted);");
            code.AppendLine($"            if ({paramName}ValidateContext.ValidationErrors is {{ Count: > 0 }} {paramName}RawErrors)");
            code.AppendLine("            {");
            code.AppendLine(
                $"                var {paramName}Errors = new {WellKnownTypes.Fqn.Dictionary}<string, string[]>({paramName}RawErrors.Count);");
            code.AppendLine($"                foreach (var {paramName}Entry in {paramName}RawErrors)");
            code.AppendLine("                {");
            code.AppendLine($"                    var {paramName}List = {paramName}Entry.Value;");
            code.AppendLine($"                    var {paramName}Messages = new string[{paramName}List.Count];");
            code.AppendLine($"                    for (var {paramName}Idx = 0; {paramName}Idx < {paramName}List.Count; {paramName}Idx++)");
            code.AppendLine($"                        {paramName}Messages[{paramName}Idx] = {paramName}List[{paramName}Idx].ErrorMessage;");
            code.AppendLine($"                    {paramName}Errors[{paramName}Entry.Key] = {paramName}Messages;");
            code.AppendLine("                }");
            code.AppendLine(
                $"                return {WellKnownTypes.Fqn.TypedResults.ValidationProblem}({paramName}Errors);");
            code.AppendLine("            }");
        }

        code.AppendLine();
    }

    private static void EmitBindFailHelper(StringBuilder code, string returnTypeFqn, bool isAsync,
        bool useValidationProblem)
    {
        var returnType = isAsync ? returnTypeFqn : $"Task<{returnTypeFqn}>";

        if (useValidationProblem)
        {
            // Use ValidationProblem to match the Results<..., ValidationProblem, ...> union type
            const string ValidationProblemExpr =
                $"{WellKnownTypes.Fqn.TypedResults.ValidationProblem}(new {WellKnownTypes.Fqn.Dictionary}<string, string[]> {{ [param] = [reason] }})";
            var returnExpr =
                isAsync ? ValidationProblemExpr : $"Task.FromResult<{returnTypeFqn}>({ValidationProblemExpr})";

            code.AppendLine($"            static {returnType} BindFail(string param, string reason)");
            code.AppendLine($"                => {returnExpr};");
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

            const string BadRequestExpr =
                $"{WellKnownTypes.Fqn.TypedResults.BadRequest}(CreateBindProblem(param, reason))";
            var returnExpr = isAsync ? BadRequestExpr : $"Task.FromResult<{returnTypeFqn}>({BadRequestExpr})";

            code.AppendLine($"            static {returnType} BindFail(string param, string reason)");
            code.AppendLine($"                => {returnExpr};");
        }

        code.AppendLine();
    }

    private static void EmitBindFail415Helper(StringBuilder code, string returnTypeFqn, bool isAsync)
    {
        const string Expr = $"{WellKnownTypes.Fqn.TypedResults.StatusCode}(415)";
        var returnExpr = isAsync ? Expr : $"Task.FromResult<{returnTypeFqn}>({Expr})";
        var returnType = isAsync ? returnTypeFqn : $"Task<{returnTypeFqn}>";

        code.AppendLine($"            static {returnType} BindFail415()");
        code.AppendLine($"                => {returnExpr};");
        code.AppendLine();
    }

    private static void EmitFormContentTypeGuard(StringBuilder code)
    {
        code.AppendLine(
            "            if (!ctx.Request.HasFormContentType) return BindFail415();");
        code.AppendLine("            var form = await ctx.Request.ReadFormAsync(ctx.RequestAborted);");
        code.AppendLine();
    }

    /// <summary>
    ///     Context for invoker emission, holding precomputed values and providing helper methods.
    /// </summary>
    private readonly record struct InvokerContext(
        SuccessResponseInfo SuccessInfo,
        UnionTypeResult UnionResult,
        bool HasFormBinding,
        bool HasBodyBinding,
        bool NeedsAwait,
        int Index)
    {
        public string WrapperName => $"Invoke_Ep{Index}";
        public string CoreName => $"Invoke_Ep{Index}_Core";

        public string WrapReturn(string expr)
        {
            return NeedsAwait ? expr : $"Task.FromResult<{UnionResult.ReturnTypeFqn}>({expr})";
        }
    }
}
