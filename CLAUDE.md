# ErrorOrX

also check https://dev.azure.com/dnceng/public/_artifacts/feed/dotnet11/NuGet/dotnet-aspnet-codegenerator/overview/11.0.0-preview.1.26555.5 decompile with "ref help" https://github.com/ANcpLua/RefTrace 

Source generator converting `ErrorOr<T>` handlers into ASP.NET Core Minimal API endpoints with full Native AOT support.

## Automatic Routing (for Claude)

**Always invoke** `/working-in-erroror` skill when starting work in this repo.

| Task              | Use                                             |
|-------------------|-------------------------------------------------|
| Implementation    | Task tool → `erroror-generator-specialist`      |
| Debugging         | Task tool → `deep-debugger`                     |
| Before completion | Run `dotnet build` + `dotnet test`, show output |
| Cross-repo work   | Invoke `/ancplua-ecosystem` first               |

## Quick Reference

```bash
dotnet build ErrorOrX.slnx
dotnet test --solution ErrorOrX.slnx # VERIFY
dotnet pack src/ErrorOrX/ErrorOrX.csproj -c Release
dotnet pack src/ErrorOrX.Generators/ErrorOrX.Generators.csproj -c Release
```

> **Note**: The `# VERIFY` comment bypasses the MTP smart-test-filtering hook that blocks full suite runs. Always
> include it for verification runs.

## What the Generator Does

Convert `ErrorOr<T>` handlers into fully-wired ASP.NET endpoints:

```
User writes:                         Generator produces:
[Get("/todos/{id:guid}")]             app.MapGet("/todos/{id:guid}", (Delegate)Invoke_Ep1)
ErrorOr<Todo> GetById(Guid id)  ->       .WithName("TodoApi_GetById")
                                         .WithMetadata(new ProducesResponseTypeMetadata(...))
                                         .RequireAuthorization("Admin")
                                         ;

                                     static async Task<Results<Ok<Todo>, ...>> Invoke_Ep1(HttpContext ctx)
                                     {
                                         return await Invoke_Ep1_Core(ctx);
                                     }

                                     static Task<Results<Ok<Todo>, ...>> Invoke_Ep1_Core(...)
                                     {
                                         var result = TodoApi.GetById(id);
                                         return result switch
                                         {
                                             Failure failure => Fail(failure),
                                             Success<Todo> success => TypedResults.Ok(success.Value),
                                             null => throw new InvalidOperationException(...)
                                         };
                                     }
```

## Core Generator Patterns

### Match the union's cases

`ErrorOr<T>` is the C# 15 union `ErrorOr<T>(Success<T>, Failure)` (on `main` since 2026-12-07, ships with 7.0.0).
Generated code reads it only through its cases: one switch expression with an arm per case and a `null` arm for
`default(ErrorOr<T>)`, reading `success.Value` and `failure.Errors`:

```csharp
return result switch
{
    global::ErrorOr.Failure failure => Fail(failure), // ToProblem(failure.Errors) without a Results<...> union
    global::ErrorOr.Success<global::Todo> success => TypedResults.Ok(success.Value),
    null => throw new global::System.InvalidOperationException("... returned default(ErrorOr<T>) ...")
};
```

**Why**: the case arms couple the output to the union's shape alone, and the compiler checks the switch for
completeness in the consumer's build (CS8509 when the union gains a case). The convenience members (`IsError`,
`SuccessValue`, `Errors`, `Match`) throw on the wrong case and hide that check, so the generator leaves them to
application code.

A switch *statement* that names both cases and `null` is not emitted: for it the SDK 11.0.100 compiler (Roslyn
5.12.0-1.26529.118) emits invalid IL in an optimized build of a non-async method, and the call throws
`InvalidProgramException` (measured 2026-12-07; the runtime's statements use `case null: break;` and throw after
the switch, see `src/ErrorOrX/ErrorOr.Switch.cs`). Recheck with a newer SDK before relying on that form.

### AOT Wrapper Pattern

Two-method pattern ensures Native AOT compatibility and OpenAPI visibility:

```csharp
// Wrapper - returns typed Results<...> for OpenAPI metadata
// MapGet uses (Delegate)Invoke_Ep1 to force the Delegate overload
private static async Task<Results<Ok<Todo>, NotFound<PD>>> Invoke_Ep1(HttpContext ctx)
{
    return await Invoke_Ep1_Core(ctx);
}

// Core - returns typed Results<...> with handler logic
private static Task<Results<Ok<Todo>, NotFound<ProblemDetails>>> Invoke_Ep1_Core(HttpContext ctx)
{
    // ... handler logic using minimal interface
}
```

**Why**: Without `(Delegate)` cast, `Func<HttpContext, Task<T>>` matches `RequestDelegate` — endpoints become invisible
to OpenAPI. The cast forces `RequestDelegateFactory` to process the delegate, enabling typed return inspection.

### Middleware Emission

Wrapper delegates lose original method attributes. Generator MUST emit:

- `.RequireAuthorization()` for `[Authorize]`
- `.RequireRateLimiting()` for `[EnableRateLimiting]`
- `.CacheOutput()` for `[OutputCache]`
- `.RequireCors()` for `[EnableCors]`

## Smart Parameter Binding

| Priority | Condition                                                                                               | Binding          |
|----------|---------------------------------------------------------------------------------------------------------|------------------|
| 1        | Explicit attribute (`[FromBody]`, `[FromServices]`, etc.)                                               | As specified     |
| 2        | Special types (`HttpContext`, `CancellationToken`)                                                      | Auto-detected    |
| 3        | Parameter name matches route `{param}`                                                                  | Route            |
| 4        | Primitive type not in route                                                                             | Query            |
| 5        | Interface type                                                                                          | Service          |
| 6        | Abstract type                                                                                           | Service          |
| 7        | Service naming (`I*Service`, `*Repository`, `*Handler`, `*Manager`, `*Provider`, `*Factory`, `*Client`) | Service          |
| 8        | POST/PUT/PATCH + complex type                                                                           | **Body**         |
| 9        | GET/DELETE + complex type                                                                               | **Error EOE021** |
| 10       | Final fallback                                                                                          | Service          |

```csharp
// Smart binding infers:
// - req -> Body (POST + complex)
// - svc -> Service (interface)
// - id -> Route (matches {id})
[Post("/todos")]
public static ErrorOr<Todo> Create(CreateTodoRequest req, ITodoService svc) => ...

// EOE021 error - GET with complex type requires explicit binding
[Get("/todos")]
public static ErrorOr<List<Todo>> Search(SearchFilter filter) => ...  // Error
public static ErrorOr<List<Todo>> Search([FromQuery] SearchFilter filter) => ...  // OK
```

## ErrorType to HTTP Mapping (RFC 9110)

| ErrorType    | HTTP | TypedResult                           |
|--------------|------|---------------------------------------|
| Validation   | 400  | ValidationProblem                     |
| Unauthorized | 401  | UnauthorizedHttpResult                |
| Forbidden    | 403  | ForbidHttpResult                      |
| NotFound     | 404  | NotFound\<ProblemDetails\>            |
| Conflict     | 409  | Conflict\<ProblemDetails\>            |
| Failure      | 500  | InternalServerError\<ProblemDetails\> |
| Unexpected   | 500  | InternalServerError\<ProblemDetails\> |

## Diagnostics Summary

| Category           | IDs                            | Description                                                                 |
|--------------------|--------------------------------|-----------------------------------------------------------------------------|
| Handler validation | EOE001-002                     | Invalid return type, must be static                                         |
| Route validation   | EOE003-005                     | Unbound parameter, duplicate route, invalid pattern                         |
| Binding validation | EOE006, EOE008-021             | Multiple body, invalid binding types, ambiguous binding                     |
| Union types        | EOE022-024                     | Too many types, unknown factory, undocumented interface                     |
| JSON/AOT           | EOE007, EOE025-026, EOE034-036 | Not serializable, missing CamelCase, missing context, validation reflection |
| API versioning     | EOE027-031                     | Version-neutral conflicts, undeclared versions                              |
| Route/naming       | EOE032-033                     | Duplicate route params, non-PascalCase method names                         |

## Consumer Setup

### Minimal

```csharp
var builder = WebApplication.CreateSlimBuilder(args);
builder.Services.AddErrorOrEndpoints(); // MapErrorOrEndpoints() throws at startup without it
var app = builder.Build();
app.MapErrorOrEndpoints();
app.Run();
```

### With AOT JSON Context (Required for Native AOT)

```csharp
// 1. Define your JSON context
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(YourRequestType))]
[JsonSerializable(typeof(YourResponseType))]
[JsonSerializable(typeof(ProblemDetails))]
[JsonSerializable(typeof(HttpValidationProblemDetails))]
internal partial class AppJsonSerializerContext : JsonSerializerContext { }

// 2. Register with ErrorOrEndpoints
builder.Services.AddErrorOrEndpoints()
    .UseJsonContext<AppJsonSerializerContext>()
    .WithCamelCase()
    .WithIgnoreNulls();

var app = builder.Build();
app.MapErrorOrEndpoints();
```

**Critical**: Roslyn generators cannot see other generators' output. You MUST create your own `JsonSerializerContext`.

## Source of Truth Files

| File                | Owns                                               |
|---------------------|----------------------------------------------------|
| `Descriptors.cs`    | All diagnostics (EOE001-EOE036)                    |
| `ErrorMapping.cs`   | ErrorType names, HTTP codes, TypedResult factories |
| `Models/*.cs`       | All data structures (EndpointDescriptor, EndpointParameters, RouteModels, ValidationModels, …) |
| `WellKnownTypes.cs` | All FQN string constants                           |
| `RouteValidator.cs` | Route validation, parameter lookup building        |

## Project Structure

```
src/
  ErrorOrX/                    # Runtime library (net11.0)
  ErrorOrX.Generators/         # Source generator (netstandard2.0)
tests/
  ErrorOrX.Tests/              # Runtime unit tests
  ErrorOrX.Generators.Tests/   # Generator snapshot tests
  ErrorOrX.Integration.Tests/  # HTTP parity tests
```

## Dependencies

| Package                          | Version source                                         | Purpose                         |
|----------------------------------|--------------------------------------------------------|---------------------------------|
| ANcpLua.Roslyn.Utilities.Sources | `Version.props` `ANcpLuaRoslynUtilitiesVersion`        | Incremental generator utilities |
| ANcpLua.Roslyn.Utilities.Testing | `Version.props` `ANcpLuaRoslynUtilitiesVersion`        | Generator testing framework     |
| ANcpLua.Analyzers                | ANcpLua.NET.Sdk (`global.json` `msbuild-sdks`)         | Code quality analyzers          |
| Microsoft.CodeAnalysis.CSharp    | `Version.props` `MicrosoftCodeAnalysisCSharpVersion`   | Roslyn APIs                     |
| xunit.v3.mtp-v2                  | `Version.props` `XunitV3MtpV2Version`                  | Testing framework               |
| AwesomeAssertions                | ANcpLua.NET.Sdk                                        | Fluent assertions               |
| ANcpLua.Fprog.Analyzers          | `Version.props` `ANcpLuaFprogAnalyzersVersion`         | Union rules, functional core    |

## Union rules and the functional core

`Directory.Build.targets` runs ANcpLua.Fprog.Analyzers on every project (`PrivateAssets="all"`, so packages don't
depend on it). Its union rules check every match over `ErrorOr<T>`: FP0404 (a `default` or `new()` union), FP0501
(a catch-all arm), FP0502 (a switch statement that misses a case) and FP0503 (`is`/`as` picking one case). They
report warnings, which `TreatWarningsAsErrors` turns into build errors here. Match with a `switch` that names
`Success<T>`, `Failure` and `null`. `tests/ErrorOrX.Tests/ErrorOr/ErrorOr.DefaultTests.cs` creates the empty union
on purpose, so `.editorconfig` switches FP0404 off for that file alone.

`Error`, `ErrorType` and the result markers (`Success`, `Created`, `Updated`, `Deleted`, `Result`) carry
`[Fprog.FunctionalCore]`, so a finding of the functional rules (pure, immutable, total) in them fails the build;
`FunctionalCoreTests` pins that list, because removing a mark takes a type out of the checks without a diagnostic.
`ErrorOr<T>`, `Success<T>` and `Failure` are outside the core: the empty union and invalid arguments throw
(FP0301), the async members return tasks (FP0802), the void members and `Deconstruct` return nothing (FP0101).
Marking the union core produced 532 findings with Fprog 0.16.0 (measured 2026-12-07).

## Before Writing New Code

**Search for existing implementations first.** Common duplication areas:

| Concept            | Owner                                        | Do NOT duplicate in                          |
|--------------------|----------------------------------------------|----------------------------------------------|
| Unwrap nullable    | `ErrorOrContext.UnwrapNullable(ITypeSymbol)` | `TypeNameHelper.UnwrapNullable(string)`      |
| Type comparison    | Roslyn `ITypeSymbol.Equals`                  | `TypeNameHelper.TypeNamesMatch()`            |
| Route parameters   | -                                            | `RouteValidator.BuildRouteParameterLookup()` |
| Param binding emit | `BindingCodeEmitter`                         | Emitter.cs (call directly, no wrappers)      |
| Wrap return exprs  | `InvokerContext.WrapReturn()`                | Local functions in emit methods              |
