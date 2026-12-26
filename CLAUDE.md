# ErrorOrX

also check https://dev.azure.com/dnceng/public/_artifacts/feed/dotnet11/NuGet/dotnet-aspnet-codegenerator/overview/11.0.0-preview.1.26555.5 decompile with "ref help" https://github.com/ANcpLua/RefTrace 

Source generator converting `ErrorOr<T>` handlers into ASP.NET Core Minimal API endpoints with full Native AOT support.

## Quick Reference

```bash
dotnet build ErrorOrX.slnx
dotnet test --solution ErrorOrX.slnx # VERIFY
dotnet tool run ref warnings ErrorOrX.slnx --gate -c Debug
dotnet pack src/ErrorOrX/ErrorOrX.csproj -c Release
dotnet pack src/ErrorOrX.Generators/ErrorOrX.Generators.csproj -c Release
```

The first three commands are the gate before a push. The third is described under "Warnings" below; run
`dotnet tool restore` once for it.

> **Note**: The `# VERIFY` comment bypasses the MTP smart-test-filtering hook that blocks full suite runs. Always
> include it for verification runs.

## Warnings

What the compiler, the .NET analyzers and Rider report as a warning comes from the shared rule set that
ANcpLua.NET.Sdk brings since 4.2.1 (the set's spec is `docs/specs/shared-rule-set.md` in `ANcpLua/ANcpLua.NET.Sdk`).
Since 6.0.0 (2026-12-11) it is an additional MSBuild SDK: every project is on `Microsoft.NET.Sdk` or
`Microsoft.NET.Sdk.Web`, `Directory.Build.props` names `<Sdk Name="ANcpLua.NET.Sdk"/>` once, and `global.json` pins
the version under `msbuild-sdks`, where Renovate (`renovate.json`, rules from `ANcpLua/renovate-config`) bumps it. The SDK sets defaults and adds two
analyzers: ANcpLua.Ward (since 6.1) and, since 6.2 (2026-12-13), Microsoft.CodeAnalysis.BannedApiAnalyzers, which it ships, with
its banned-API list (RS0030). The repository's own `BannedSymbols.txt` repeated 38 of its entries (RS0031) and was deleted
then. `Directory.Build.targets` adds every other analyzer package, and they keep their own defaults: the set leaves their
rules to this repository.
`Directory.Build.props` treats warnings as errors in every configuration and adds the global usings `System.Text`,
`System.Globalization` and `System.Diagnostics.CodeAnalysis`, which the SDK added until 5.1.

- `dotnet tool run ref warnings ErrorOrX.slnx --gate -c Debug` builds the solution and runs Rider's inspections,
  and fails on each warning or error of either. It is the third gate command above and the job of `warnings.yml`
  (`.github/workflows/CLAUDE.md`). `dotnet-tools.json` pins both tools: `ref` (RefTrace) and `jb`, which `ref`
  runs for Rider's part. Without `--gate` the command lists each finding with its engine and a link to the rule,
  and `--files <file>...` limits the list to the files you changed. On this Mac the step took 34 to 40 s on
  2026-12-10.
- Fix a finding by a text edit where it is reported, then run again: the set holds rules whose fix is such an
  edit, and the second run shows whether the fix brought a new finding.
- A rule that is wrong for this repository is switched in `.editorconfig`, with the reason in a comment above the
  key, so the decision stands in one place. On 2026-12-12 two keys hold this repository's decision against what
  the SDK or an analyzer package may ship: IDE0320 (a lambda that captures nothing is `static`) is a warning here,
  and Rider's `NotAccessedPositionalProperty.Local` is off for
  `ErrorOr.EqualityTests.cs`, whose tests tell two `Person` records apart by `Name` through the record's `Equals`,
  which Rider does not count as a read (without the key the gate reported that one line on 2026-12-11). A Rider key
  goes in `.editorconfig`: a higher-level `.globalconfig` does not override it for `jb` (the set's spec). SDK 5.1.21
  turned `NotAccessedPositionalProperty.Local` on again; the six other findings in the tests were fixed by deleting
  the property nothing reads, as `SwitchAsyncTests.cs` already does with `record Person;`. SDK 5.1.19 dropped the
  `#pragma warning disable RS1035` in `SnapshotIntegrityTests.cs` (it leaves test projects out of the analyzer
  rules).
- No project file has a `NoWarn` (2026-12-10). A `NoWarn` hides a line from the build and from `ref warnings`
  alike, so a new one takes a finding out of the gate without a trace. The entries the project files had until
  then named rules the set turns off, rules that reported nothing, and three lines that were fixed at their
  cause instead: NETSDK1023 (the duplicate Microsoft.CodeAnalysis.CSharp that SDK 5.x added to analyzer and generator
  projects; 6.0 adds no package), NU5128 (`lib/net11.0/_._` in the generator's package) and ERP022 (the generator no
  longer compiles `Data/DataReaderExtensions.cs` of ANcpLua.Roslyn.Utilities.Sources).
- `samples/ErrorOrX.Samples.Diagnostics` fails to build on purpose and has a solution of its own,
  `samples/ErrorOrX.Samples.Diagnostics.slnx`. Rider's inspections report the demo's EOE diagnostics (9 errors
  and 1 warning on 2026-12-10) for every solution that lists the project, also one that does not build it, so
  `ErrorOrX.slnx` does not list it.

## What the Generator Does

Convert `ErrorOr<T>` handlers into fully-wired ASP.NET endpoints:

```
User writes:                         Generator produces:
[Get("/todos/{id:guid}")]             RequestDelegate __rd1 = Invoke_Ep1;
ErrorOr<Todo> GetById(Guid id)  ->   app.MapGet("/todos/{id:guid}", __rd1)
                                         .WithName("TodoApi_GetById")
                                         .WithMetadata(__rd1.Method)
                                         .WithMetadata(new ProducesResponseTypeMetadata(...))
                                         .RequireAuthorization("Admin")
                                         ;

                                     static Task Invoke_Ep1(HttpContext ctx)
                                     {
                                         var result = TodoApi.GetById(id);
                                         Results<Ok<Todo>, ...> httpResult = result switch
                                         {
                                             Failure failure => Fail(failure),
                                             Success<Todo> success => TypedResults.Ok(success.Value),
                                             null => throw new InvalidOperationException(...)
                                         };
                                         return httpResult.ExecuteAsync(ctx);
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

The generator keeps the switch expression for compile-time exhaustiveness (CS8509). The earlier `case null: break;`
workaround for dotnet/roslyn 85809 (invalid Release IL on SDK 11.0.100) was removed on 2026-12-09 after moving
`global.json` to SDK 11.0.101, where exhaustive switch statements compile cleanly in Release.

### AOT Invoker Pattern

Every endpoint is a single `RequestDelegate` (`Invoke_EpN`):

```csharp
// MapErrorOrEndpoints: the RequestDelegate overload, the method as metadata, explicit response metadata
RequestDelegate __rd1 = Invoke_Ep1;
var __ep1 = app.MapGet(@"/todos/{id:guid}", __rd1)
    .WithName("TodoApi_GetById")
    .WithMetadata(__rd1.Method)
    .WithMetadata(new ProducesResponseTypeMetadata(200, typeof(Todo), new[] { "application/json" }))
    .WithMetadata(new ProducesResponseTypeMetadata(404, typeof(ProblemDetails), new[] { "application/problem+json" }));

// Single RequestDelegate: binding, handler call, typed Results<...> switch, and ExecuteAsync(ctx)
// Sync handlers return Task directly (no async state machine); async handlers use async Task.
private static Task Invoke_Ep1(HttpContext ctx)
{
    var result = TodoApi.GetById(id);
    Results<Ok<Todo>, NotFound<ProblemDetails>> httpResult = result switch { ... };
    return httpResult.ExecuteAsync(ctx);
}
```

**Why** (measured 2026-12-07, SDK 11.0.100):

- The `Delegate` overloads of `MapGet`/`MapPost`/… build the endpoint with `RequestDelegateFactory`, which uses
  reflection. ASP.NET Core's Request Delegate Generator replaces that only for calls written in user source; it cannot
  intercept a call another generator emits. Up to 6.0.0 the generator passed `(Delegate)Invoke_EpN` and hid the
  resulting IL2026/IL3050 with `[UnconditionalSuppressMessage]`, so a Native AOT publish was clean and every endpoint
  failed at run time (`NotSupportedException` for `Task<Results<...>>` JSON metadata). The `RequestDelegate` overloads
  carry no `[RequiresUnreferencedCode]`/`[RequiresDynamicCode]`, and `MapErrorOrEndpoints` has no suppression, so a
  generated call that reaches reflection again warns at publish.
- `EndpointMetadataApiDescriptionProvider` lists only endpoints that carry a `MethodInfo`; ASP.NET adds one for
  `Delegate` handlers, not for `RequestDelegate`s. `.WithMetadata(__rdN.Method)` puts the invoker's method there, so
  the endpoint stays in the OpenAPI document.
- Nothing infers response types from the `Results<...>` union any more, so `EndpointMetadataEmitter` states them all:
  a body-less response is `typeof(void)` (ApiExplorer drops a `null` type), 400 is the union's 400 member
  (`HttpValidationProblemDetails` or `ProblemDetails`), SSE is `SseItem<T>`. The sample's OpenAPI document kept its
  16 paths, 22 operations, status codes, bodies and parameters across the change; the 400 schema of 15 operations
  became the `ProblemDetails` those endpoints return instead of an `anyOf` that also listed
  `HttpValidationProblemDetails`.
- Assigning the switch expression (and `BindFail`/`BindFail415`/`Fail` local functions) to `Results<...>` keeps
  compile-time checking of every result against the declared responses without a separate `Invoke_EpN_Core` wrapper or
  `Task.FromResult<Results<...>>` allocations.
- `tests/ErrorOrX.Integration.Tests/EndpointMetadataTests.cs` pins these points under JIT; `aot-publish.yml` publishes
  the sample as Native AOT and sends it requests.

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
| JSON/AOT           | EOE007, EOE025-026, EOE034, EOE036 | Not serializable, missing CamelCase, missing context, validation reflection |
| API versioning     | EOE027-031                     | Version-neutral conflicts, undeclared versions                              |
| Route/naming       | EOE032-033                     | Duplicate route params, non-PascalCase method names                         |
| Union usage        | EOE037                         | `ErrorOr<T>.Value` (the union's case) read outside a pattern                |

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
| `Descriptors.cs`    | Generator diagnostics (EOE001-EOE034, EOE036); EOE037 lives in `src/ErrorOrX.Analyzers/UnionDescriptors.cs` (packed into `ErrorOrX`) |
| `ErrorMapping.cs`   | ErrorType names, HTTP codes, TypedResult factories |
| `Models/*.cs`       | All data structures (EndpointDescriptor, EndpointParameters, RouteModels, ValidationModels, …) |
| `WellKnownTypes.cs` | All FQN string constants                           |
| `RouteValidator.cs` | Route validation, parameter lookup building        |

## Project Structure

```
src/
  ErrorOrX/                    # Runtime library (net11.0, bundles ErrorOrX.Analyzers.dll)
  ErrorOrX.Analyzers/          # Runtime usage analyzer (netstandard2.0, EOE037)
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
| ANcpLua.Ward                     | ANcpLua.NET.Sdk 6.1+ (`global.json`)                   | Rules for mistakes agents make  |
| Microsoft.CodeAnalysis.BannedApiAnalyzers | ANcpLua.NET.Sdk 6.2+ (`global.json`)          | RS0030 on the SDK's banned list |
| Microsoft.CodeAnalysis.CSharp    | `Version.props` `MicrosoftCodeAnalysisCSharpVersion`   | Roslyn APIs                     |
| xunit.v3.mtp-v2                  | `Version.props` `XunitV3MtpV2Version`                  | Testing framework               |
| AwesomeAssertions                | `Version.props` `AwesomeAssertionsVersion`             | Fluent assertions               |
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
`warnings.yml` also runs `ref effects --pure` on `ErrorOrX.dll` (100% pure), `ErrorOr.Analyzers.UnionDescriptors`, and the pure core models/validators/resolvers of `ErrorOrX.Generators.dll`, and rejects any `"FP0901` suppression under `src/`.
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
