# ErrorOrX.Generators

Roslyn source generator and analyzers for ErrorOrX. Target: `netstandard2.0`.

## What It Generates

Converts `ErrorOr<T>` methods with route attributes into ASP.NET Core Minimal API endpoints:

```csharp
[Get("/todos/{id:guid}")]
public static ErrorOr<Todo> GetById(Guid id) => ...
```

Outputs:

- `MapErrorOrEndpoints()` extension method
- Typed `Results<...>` union per endpoint, with explicit OpenAPI response metadata
- Automatic parameter binding with smart inference
- Middleware attribute emission
- JSON serialization context (optional)

## Core Generator Patterns

### Match the union's cases

`ErrorOr<T>` is the C# 15 union `ErrorOr<T>(Success<T>, Failure)`. Generated code reads it through one switch
expression over its cases, `success.Value` and `failure.Errors`, with a `null` arm that throws for
`default(ErrorOr<T>)`; the convenience members (`IsError`, `SuccessValue`, `Errors`, `Match`) stay in application
code. The root `CLAUDE.md` ("Match the union's cases") gives the reasons (the switch expression keeps CS8509
completeness checking; dotnet/roslyn 85809 was fixed in SDK 11.0.101, verified 2026-12-09).

### AOT Invoker Pattern

```csharp
// MapCallEmitter: RequestDelegate overload + the invoker's MethodInfo (OpenAPI lists only endpoints that carry one)
global::Microsoft.AspNetCore.Http.RequestDelegate __rd1 = Invoke_Ep1;
var __ep1 = app.MapGet(@"/todos/{id:guid}", __rd1)
    .WithName("TodoApi_GetById")
    .WithMetadata(__rd1.Method)
    // EndpointMetadataEmitter: every response type, explicitly
    ...;

// Single RequestDelegate: sync endpoints return ExecuteAsync(ctx) directly; async endpoints await it
private static Task Invoke_Ep1(HttpContext ctx)
{
    if (!TryGetRouteValue(ctx, "id", out var p0Raw) || !Guid.TryParse(p0Raw, out var p0))
        return BindFail("id", "has invalid format").ExecuteAsync(ctx);
    var result = TodoApi.GetById(p0);
    // one arm per ErrorOr<T> case; typed Results<...> keeps compile-time response checking
    Results<Ok<Todo>, NotFound<ProblemDetails>> httpResult = result switch
    {
        Failure failure => Fail(failure),
        Success<Todo> success => TypedResults.Ok(success.Value),
        null => throw new InvalidOperationException("... returned default(ErrorOr<T>) ...")
    };
    return httpResult.ExecuteAsync(ctx);

    static Results<Ok<Todo>, NotFound<ProblemDetails>> Fail(Failure failure) { /* ProblemDetails, switch on first.Type */ }
}
```

**Why**: the `Delegate` overloads build endpoints with the reflection-based `RequestDelegateFactory`, which fails under
Native AOT (ASP.NET's Request Delegate Generator does not intercept calls another generator emits); the
`RequestDelegate` overloads need no reflection and carry no trim/AOT attributes, so `MapErrorOrEndpoints` has no
`[UnconditionalSuppressMessage]`. Because no factory reads the `Results<...>` union, `EndpointMetadataEmitter` writes
every response type itself: `typeof(void)` for a body-less response, the union's 400 member, `SseItem<T>` for SSE.
The root `CLAUDE.md` ("AOT Invoker Pattern") has the measurements.

## Generator Pipeline

```
Initialize.cs -> Extractor.cs -> ParameterBinding.cs -> RouteValidator.cs -> Emitter.cs
     |               |                  |                     |                  |
  Syntax         Extract           Classify             Validate            Generate
  Provider       Methods           Params               Routes              Code
```

## Parameter Binding Classification

Priority order in `ClassifyParameter()`:

1. **Explicit attributes** - `[FromBody]`, `[FromServices]`, etc.
2. **Special types** - `HttpContext`, `CancellationToken`, `IFormFile`
3. **Route match** - Parameter name in route template
4. **Primitives** - Query binding for non-route primitives
5. **Custom binding** - Types with `TryParse` or `BindAsync`
6. **Smart inference** (HTTP-aware):
    - Interface/abstract types -> Service
    - Service naming patterns -> Service
    - POST/PUT/PATCH + complex -> **Body**
    - GET/DELETE + complex -> **Error EOE021**
    - Fallback -> Service

### Service Type Detection

`IsLikelyServiceType()` detects:

- Interface with Service suffix (`ITodoService`)
- Common DI suffixes: `*Repository`, `*Handler`, `*Manager`, `*Provider`, `*Factory`, `*Client`, `*Context` (with Db)

### EOE021: Ambiguous Parameter

```csharp
// Error - GET with complex type
[Get("/todos")]
public static ErrorOr<List<Todo>> Search(SearchFilter filter) => ...

// Fix - explicit binding
public static ErrorOr<List<Todo>> Search([FromQuery] SearchFilter filter) => ...
public static ErrorOr<List<Todo>> Search([AsParameters] SearchFilter filter) => ...
```

## Key Source Files

| File                         | Responsibility                                        |
|------------------------------|-------------------------------------------------------|
| `Initialize.cs`              | Generator entry, pipeline orchestration               |
| `ParameterBinding.cs`        | Parameter classification and smart inference          |
| `Emitter.cs`                 | Code generation (mappings, JSON context, AOT invoker) |
| `MapCallEmitter.cs`          | `RequestDelegate` map call, name, MethodInfo metadata |
| `EndpointMetadataEmitter.cs` | Tags, accepts, produces (response types), middleware  |
| `Extractor.cs`               | Method/attribute extraction                           |
| `Analyzer.cs`                | JSON context detection, AOT validation                |
| `Descriptors.cs`             | Generator diagnostics (EOE001-EOE034, EOE036); EOE037 ships in `ErrorOrX.Analyzers` |
| `ErrorMapping.cs`            | ErrorType -> HTTP status mapping                      |
| `WellKnownTypes.cs`          | FQN string constants                                  |
| `RouteValidator.cs`          | Route validation and parameter lookup                 |
| `ResultsUnionTypeBuilder.cs` | Build Results<...> union types                        |

## Internal Generator Helpers

| Helper                                 | Purpose                                              |
|----------------------------------------|------------------------------------------------------|
| `Helpers/EquatableArray.cs`            | Value-equatable array for incremental caching        |
| `Helpers/DiagnosticFlow.cs`            | Railway-oriented error/diagnostic carrier (`LocationInfo`, `DiagnosticInfo`, `DiagnosticFlow<T>`) |
| `Helpers/PipelineExtensions.cs`        | `CollectAsEquatableArray`, `WhereNotNull`, `SelectFlow`, `ReportAndContinue`, `IsToggleEnabled` |
| `Helpers/RoslynExtensions.cs`          | Symbol, attribute, compilation, and header helpers   |
| `Helpers/StringExtensions.cs`          | Type-name, identifier, escaping, and ordinal helpers |
| `Polyfills/CompilerPolyfills.cs`       | `netstandard2.0` compiler polyfills (`IsExternalInit`, nullability attributes, `Index`/`Range`) |

## MSBuild Properties

```xml
<PropertyGroup>
  <ErrorOrGenerateJsonContext>false</ErrorOrGenerateJsonContext>  <!-- Default: false -->
</PropertyGroup>
```

When user has `JsonSerializerContext`, generator emits `ErrorOrJsonContext.MissingTypes.g.cs` with copy-paste
attributes.

## Testing

```bash
dotnet test --project tests/ErrorOrX.Generators.Tests
dotnet test --project tests/ErrorOrX.Generators.Tests --filter-class "*ResultsUnionTypeBuilder*"
```

## Package Structure

```
analyzers/dotnet/cs/
  ErrorOrX.Generators.dll
build/
  ErrorOrX.Generators.props     (MSBuild properties)
```
