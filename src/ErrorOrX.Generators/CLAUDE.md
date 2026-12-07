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
code. The root `CLAUDE.md` ("Match the union's cases") gives the reasons and the compiler issue that rules out an
exhaustive switch statement (dotnet/roslyn 85809 in SDK 11.0.100, measured 2026-12-07; expected fixed in 11.0.101).

### AOT Wrapper Pattern

```csharp
// MapCallEmitter: RequestDelegate overload + the wrapper's MethodInfo (OpenAPI lists only endpoints that carry one)
global::Microsoft.AspNetCore.Http.RequestDelegate __rd1 = Invoke_Ep1;
var __ep1 = app.MapGet(@"/todos/{id:guid}", __rd1)
    .WithName("TodoApi_GetById")
    .WithMetadata(__rd1.Method)
    // EndpointMetadataEmitter: every response type, explicitly
    ...;

// Wrapper - the RequestDelegate; writes the core's typed result
private static async Task Invoke_Ep1(HttpContext ctx)
{
    var result = await Invoke_Ep1_Core(ctx);
    await result.ExecuteAsync(ctx);
}

// Core - returns the typed Results<...> (sync core wraps results with Task.FromResult)
private static Task<Results<Ok<Todo>, NotFound<ProblemDetails>>> Invoke_Ep1_Core(HttpContext ctx)
{
    var id = Guid.Parse((string)ctx.Request.RouteValues["id"]!);
    var result = TodoApi.GetById(id);
    // one arm per ErrorOr<T> case; Fail maps the first error to the matching Results<...> member
    return result switch
    {
        Failure failure => Fail(failure),
        Success<Todo> success => Task.FromResult<Results<Ok<Todo>, NotFound<ProblemDetails>>>(TypedResults.Ok(success.Value)),
        null => throw new InvalidOperationException("... returned default(ErrorOr<T>) ...")
    };

    static Task<Results<Ok<Todo>, NotFound<ProblemDetails>>> Fail(Failure failure) { /* ProblemDetails, switch on first.Type */ }
}
```

**Why**: the `Delegate` overloads build endpoints with the reflection-based `RequestDelegateFactory`, which fails under
Native AOT (ASP.NET's Request Delegate Generator does not intercept calls another generator emits); the
`RequestDelegate` overloads need no reflection and carry no trim/AOT attributes, so `MapErrorOrEndpoints` has no
`[UnconditionalSuppressMessage]`. Because no factory reads the `Results<...>` union, `EndpointMetadataEmitter` writes
every response type itself: `typeof(void)` for a body-less response, the union's 400 member, `SseItem<T>` for SSE.
The root `CLAUDE.md` ("AOT Wrapper Pattern") has the measurements.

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
| `Emitter.cs`                 | Code generation (mappings, JSON context, AOT wrapper) |
| `MapCallEmitter.cs`          | `RequestDelegate` map call, name, MethodInfo metadata |
| `EndpointMetadataEmitter.cs` | Tags, accepts, produces (response types), middleware  |
| `Extractor.cs`               | Method/attribute extraction                           |
| `Analyzer.cs`                | JSON context detection, AOT validation                |
| `Descriptors.cs`             | All diagnostic definitions (EOE001-EOE036)            |
| `ErrorMapping.cs`            | ErrorType -> HTTP status mapping                      |
| `WellKnownTypes.cs`          | FQN string constants                                  |
| `RouteValidator.cs`          | Route validation and parameter lookup                 |
| `ResultsUnionTypeBuilder.cs` | Build Results<...> union types                        |

## ANcpLua.Roslyn.Utilities Used

| Utility               | Purpose                                |
|-----------------------|----------------------------------------|
| `DiagnosticFlow<T>`   | Railway-oriented error handling        |
| `.SelectFlow()`       | Transform with diagnostic collection   |
| `EquatableArray<T>`   | Value-equality for incremental caching |
| `AwaitableContext`    | Unwrap `Task<T>`, `ValueTask<T>`       |
| `CollectionContext`   | Unwrap collections                     |
| `.WithTrackingName()` | Add step name for cache verification   |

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
  ANcpLua.Roslyn.Utilities.dll  (bundled)
build/
  ErrorOrX.Generators.props     (MSBuild properties)
```
