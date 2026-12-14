# ErrorOrX

[![NuGet](https://img.shields.io/nuget/v/ErrorOrX.Generators.svg)](https://www.nuget.org/packages/ErrorOrX.Generators/)
[![NuGet Downloads](https://img.shields.io/nuget/dt/ErrorOrX.Generators.svg)](https://www.nuget.org/packages/ErrorOrX.Generators/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)

Railway-Oriented Programming for .NET with source-generated ASP.NET Core Minimal API integration. Zero boilerplate, full
Native AOT support.

## Features

- **Discriminated Unions** — `ErrorOr<T>` holds a value or a list of typed errors; from 7.0.0 it is a C# 15 `union`
- **Fluent API** — `Then`, `Else`, `Match`, `Switch`, `FailIf`
- **Nullable Extensions** — `OrNotFound()`, `OrValidation()`, …
- **Source Generator** — Auto-generates `MapErrorOrEndpoints()` from attributed static methods
- **Smart Binding** — Automatic parameter inference based on HTTP method and type
- **OpenAPI Ready** — Typed `Results<…>` unions for complete API documentation
- **Native AOT** — Reflection-free code generation with JSON serialization contexts
- **Middleware Pass-Through** — `[Authorize]`, `[EnableRateLimiting]`, `[OutputCache]`, `[EnableCors]` → fluent calls
- **API Versioning** — Integrates with `Asp.Versioning.Http` for versioned endpoint groups
- **36 Analyzers** — Real-time IDE feedback for route conflicts, binding errors, AOT compatibility, and union usage

For the full mental model of what your code becomes after the generator runs, see [CLAUDE.md](CLAUDE.md).

## Installation

```bash
dotnet add package ErrorOrX.Generators
```

Includes the `ErrorOrX` runtime as a transitive dependency.

**Versions.** 7.0.0 (and 6.0.0) target .NET 11 (`net11.0`) and need the .NET 11 SDK. 5.4.3 is the last release for
.NET 10 (`net10.0`); with 5.4.3 the Quick Start below also needs `dotnet add package Microsoft.AspNetCore.OpenApi`,
because 5.4.3 generates its OpenAPI transformers even when that package is missing.

**Upgrading from 6.0.0 to 7.0.0.** 7.0.0 turns `ErrorOr<T>` into a C# 15 union with the cases `Success<T>` and
`Failure` ("Matching `ErrorOr<T>`" below) and fixes the 6.0.0 Native AOT runtime failure. [CHANGELOG.md](CHANGELOG.md)
lists all breaking changes.

## Quick Start

A complete app in two files that also publishes as Native AOT. Start from an empty web project:

```bash
dotnet new web -n TodoDemo
cd TodoDemo
dotnet add package ErrorOrX.Generators
```

Replace `Program.cs`:

```csharp
// Program.cs
var builder = WebApplication.CreateSlimBuilder(args);

builder.Services.AddSingleton<ITodoService, TodoService>(); // one in-memory store for all requests
builder.Services.AddErrorOrEndpoints()                      // required by MapErrorOrEndpoints()
    .UseJsonContext<AppJsonContext>();                      // JSON without reflection, for Native AOT

var app = builder.Build();
app.MapErrorOrEndpoints();
app.Run();
```

Add `TodoApi.cs`:

```csharp
// TodoApi.cs
using System.Collections.Concurrent;
using System.Text.Json.Serialization;
using ErrorOr;
using Microsoft.AspNetCore.Mvc;

public sealed record Todo(Guid Id, string Title);

public sealed record CreateTodoRequest(string Title);

public static class TodoApi
{
    [Get("/api/todos/{id:guid}")]
    public static ErrorOr<Todo> GetById(Guid id, ITodoService svc) => svc.GetById(id);

    [Post("/api/todos")]
    public static ErrorOr<Todo> Create(CreateTodoRequest request, ITodoService svc) => svc.Create(request);
}

public interface ITodoService
{
    // The generator reads [ReturnsError] to type each endpoint's error responses (EOE024 without it).
    [ReturnsError(ErrorType.NotFound, "Todo.NotFound")]
    ErrorOr<Todo> GetById(Guid id);

    [ReturnsError(ErrorType.Validation, "Todo.TitleRequired")]
    ErrorOr<Todo> Create(CreateTodoRequest request);
}

public sealed class TodoService : ITodoService
{
    private readonly ConcurrentDictionary<Guid, Todo> _todos = new();

    public ErrorOr<Todo> GetById(Guid id) =>
        _todos.GetValueOrDefault(id).OrNotFound($"Todo {id} not found");

    public ErrorOr<Todo> Create(CreateTodoRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
            return Error.Validation("Todo.TitleRequired", "Title is required.");

        var todo = new Todo(Guid.NewGuid(), request.Title);
        _todos[todo.Id] = todo;
        return todo;
    }
}

// Every type the endpoints read or write as JSON, including the error bodies.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Todo))]
[JsonSerializable(typeof(CreateTodoRequest))]
[JsonSerializable(typeof(ProblemDetails))]
[JsonSerializable(typeof(HttpValidationProblemDetails))]
internal sealed partial class AppJsonContext : JsonSerializerContext;
```

Run it, then call it from a second terminal:

```bash
dotnet run --urls http://localhost:5080
```

```bash
curl -i -X POST http://localhost:5080/api/todos -H "Content-Type: application/json" -d '{"title":"Walk the dog"}'
# 200 {"id":"<new id>","title":"Walk the dog"}
curl -i http://localhost:5080/api/todos/<new id>
# 200 {"id":"<new id>","title":"Walk the dog"}
curl -i http://localhost:5080/api/todos/00000000-0000-0000-0000-000000000000
# 404 application/problem+json with "title":"Todo.NotFound"
curl -i -X POST http://localhost:5080/api/todos -H "Content-Type: application/json" -d '{"title":""}'
# 400 application/problem+json with the Todo.TitleRequired error
```

The generator inferred every binding: `id` from the route, `request` from the JSON body, `svc` from DI.

Publish the same app as Native AOT and send the same requests to the binary:

```bash
dotnet publish -c Release -p:PublishAot=true -o out
./out/TodoDemo --urls http://localhost:5080
```

`AppJsonContext` is what makes this work: without a `JsonSerializerContext`, that publish stops with EOE026, and a
type the endpoints use that is missing from it is EOE007. [Native AOT](#native-aot) explains both.

For an OpenAPI document, add `Microsoft.AspNetCore.OpenApi`. The generator then also emits
`builder.Services.AddErrorOrOpenApi()`, which calls `AddOpenApi()` with transformers built from your XML docs and
handler signatures; serve the document with `app.MapOpenApi()`. ApiExplorer sees no parameters on the generated
`RequestDelegate` endpoints, so the transformer adds them from the generator's binding: route, query and header values,
also the members of an `[AsParameters]` type, as parameters, and form values, `IFormFile`, `IFormFileCollection` and the
members of a `[FromForm]` record as the fields of the `multipart/form-data` request body.

Full working example: [`samples/ErrorOrX.Samples.Api/Program.cs`](samples/ErrorOrX.Samples.Api/Program.cs) +
[`TodoApi.cs`](samples/ErrorOrX.Samples.Api/TodoApi.cs).

## Error → HTTP Mapping

Errors map to [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457) ProblemDetails:

| ErrorType    | HTTP | TypedResult                           |
|--------------|------|---------------------------------------|
| Validation   | 400  | `ValidationProblem` with field errors |
| Unauthorized | 401  | `UnauthorizedHttpResult`              |
| Forbidden    | 403  | `ForbidHttpResult`                    |
| NotFound     | 404  | `NotFound<ProblemDetails>`            |
| Conflict     | 409  | `Conflict<ProblemDetails>`            |
| Failure      | 500  | `InternalServerError<ProblemDetails>` |
| Unexpected   | 500  | `InternalServerError<ProblemDetails>` |
| Custom(422)  | 422  | `UnprocessableEntity<ProblemDetails>` |

Source: [`ErrorMapping.cs`](src/ErrorOrX.Generators/Models/ErrorMapping.cs).

## Error Types

```csharp
Error.Validation("User.InvalidEmail", "Email format is invalid")   // 400
Error.Unauthorized("Auth.InvalidToken", "Token has expired")       // 401
Error.Forbidden("Auth.InsufficientRole", "Admin role required")    // 403
Error.NotFound("User.NotFound", "User does not exist")             // 404
Error.Conflict("User.Duplicate", "Email already registered")       // 409
Error.Failure("Db.ConnectionFailed", "Database unavailable")       // 500
Error.Unexpected("Unknown", "An unexpected error occurred")        // 500
Error.Custom(422, "Validation.Complex", "Complex validation failed")
```

## Nullable → `ErrorOr<T>` Extensions

Error code is auto-generated from the type name (e.g., `Todo.NotFound`).

| Extension           | Error Type   | HTTP | Description              |
|---------------------|--------------|------|--------------------------|
| `.OrNotFound()`     | NotFound     | 404  | Resource not found       |
| `.OrValidation()`   | Validation   | 400  | Input validation failed  |
| `.OrUnauthorized()` | Unauthorized | 401  | Authentication required  |
| `.OrForbidden()`    | Forbidden    | 403  | Insufficient permissions |
| `.OrConflict()`     | Conflict     | 409  | State conflict           |
| `.OrFailure()`      | Failure      | 500  | Operational failure      |
| `.OrUnexpected()`   | Unexpected   | 500  | Unexpected error         |
| `.OrError(Error)`   | Any          | Any  | Custom error             |
| `.OrError(Func)`    | Any          | Any  | Lazy custom error        |

Usage in context: [`Domain/TodoService.cs`](samples/ErrorOrX.Samples.Api/Domain/TodoService.cs).

## Matching `ErrorOr<T>` (7.0.0)

From 7.0.0, `ErrorOr<T>` is the C# 15 union `ErrorOr<T>(Success<T>, Failure)`: `Success<T>` holds the value, `Failure`
holds one or more `Error`s. Match it with a `switch` that names both cases; the compiler reports a missing case
(CS8509):

```csharp
ErrorOr<Todo> result = svc.GetById(id);

string text = result switch
{
    Success<Todo> found => found.Value.Title,
    Failure failure => $"{failure.Errors.Count} error(s), first: {failure.Errors[0].Code}",
    null => throw new InvalidOperationException("default(ErrorOr<Todo>) holds no case")
};
```

- Values, errors and error arrays convert implicitly as before: `return todo;`, `return Error.NotFound(...);`.
- `Failure` is not generic, so a method returning another `ErrorOr<…>` passes it on unchanged:
  `case Failure failure: return failure;`
  ([`AdvancedErrorHandlingApi.cs:82-91`](samples/ErrorOrX.Samples.Api/AdvancedErrorHandlingApi.cs#L82-L91)).
- `default(ErrorOr<T>)` holds no case. Every member throws `InvalidOperationException` on it, except `Equals`,
  `GetHashCode` and `ToString`, so add the `null` arm where such a value can arrive.
- The accessors stay for code that checks first: `IsError`, `IsSuccess`, `Errors`, `FirstError`, `ErrorsOrEmpty`,
  and `SuccessValue` for the value. The union's own `Value` property is the case it holds.
- Code written for 6.x that reads `result.Value` still compiles wherever `object` is accepted (logging, string
  interpolation, JSON, assertions) and then passes on the `Success<T>` or `Failure` record instead of the value.
  `ErrorOrX` ships **EOE037** (warning) as a bundled Roslyn analyzer so both runtime-only and generator consumers get
  the warning; patterns such as `result is { Value: Failure }` or `result.Value is Success<T> s` are not reported.

SDK note: building from source or writing exhaustive switch statements over `ErrorOr<T>` whose sections all return or
throw (`case null` included) requires .NET SDK 11.0.101 or later; SDK 11.0.100 had dotnet/roslyn 85809 (invalid IL in
Release builds, fixed in 11.0.101, verified 2026-12-09).

## Fluent API

Chain operations railway-style — errors short-circuit the pipeline. Each operator has a worked endpoint in the sample:

| Operator        | Sample                                                                                                                                                |
|-----------------|-------------------------------------------------------------------------------------------------------------------------------------------------------|
| `Then`/`ThenAsync` | [`AdvancedErrorHandlingApi.cs:10-12`](samples/ErrorOrX.Samples.Api/AdvancedErrorHandlingApi.cs#L10-L12)                                            |
| `FailIf`           | [`AdvancedErrorHandlingApi.cs:17-21`](samples/ErrorOrX.Samples.Api/AdvancedErrorHandlingApi.cs#L17-L21) (single) · [`:41-45`](samples/ErrorOrX.Samples.Api/AdvancedErrorHandlingApi.cs#L41-L45) (chained) |
| `Else`             | [`AdvancedErrorHandlingApi.cs:25-26`](samples/ErrorOrX.Samples.Api/AdvancedErrorHandlingApi.cs#L25-L26)                                            |
| `Match`            | [`AdvancedErrorHandlingApi.cs:31-34`](samples/ErrorOrX.Samples.Api/AdvancedErrorHandlingApi.cs#L31-L34)                                            |
| `Switch`           | [`AdvancedErrorHandlingApi.cs:100-104`](samples/ErrorOrX.Samples.Api/AdvancedErrorHandlingApi.cs#L100-L104)                                        |
| `switch` over the cases | [`AdvancedErrorHandlingApi.cs:82-91`](samples/ErrorOrX.Samples.Api/AdvancedErrorHandlingApi.cs#L82-L91)                                       |

## Result Markers

For endpoints without a response body:

```csharp
Result.Success   // 200 OK
Result.Created   // 201 Created
Result.Updated   // 204 No Content
Result.Deleted   // 204 No Content
```

## `[ReturnsError]` on Interfaces

Document possible errors on interface methods — the generator reads them when building the `Results<…>` union for
OpenAPI. See [`Domain/ITodoService.cs`](samples/ErrorOrX.Samples.Api/Domain/ITodoService.cs) for five attribute usages
spanning `Failure`, `NotFound`, and `Validation`.

## Middleware Attributes

Standard ASP.NET Core attributes on handlers are translated to Minimal API fluent
calls. The generator also auto-adds `401`/`403` (for `[Authorize]`) and `429`
(for `[EnableRateLimiting]`) `ProducesResponseTypeMetadata` so OpenAPI documents
the failure modes:

| Attribute               | Emitted fluent call                               |
|-------------------------|---------------------------------------------------|
| `[Authorize(...)]`      | `.RequireAuthorization(...)`                      |
| `[EnableRateLimiting]`  | `.RequireRateLimiting(...)`                       |
| `[OutputCache]`         | `.CacheOutput(p => p.Expire(TimeSpan.From...))`   |
| `[EnableCors]`          | `.RequireCors(...)`                               |

Four worked endpoints (one per attribute, including stacked combinations):
[`samples/ErrorOrX.Samples.Api/AdminApi.cs`](samples/ErrorOrX.Samples.Api/AdminApi.cs).
Service wiring (`AddAuthorizationBuilder`, `AddRateLimiter`, `AddOutputCache`,
`AddCors`) lives in
[`Program.cs`](samples/ErrorOrX.Samples.Api/Program.cs).

## Native AOT

The generated endpoints publish and run with `PublishAot=true`. Each one is mapped through the `RequestDelegate`
overload of `MapGet`/`MapPost`/…, which never reaches the reflection-based `RequestDelegateFactory`; its response types
reach OpenAPI as explicit metadata. **6.0.0 is affected by a run-time failure** (measured 2026-12-07): it publishes
without a trim or AOT warning, but every endpoint went through `RequestDelegateFactory`, so requests answer 500 (or the
app fails at startup when middleware such as authorization lists the endpoints) with
``NotSupportedException: JsonTypeInfo metadata for type 'Task`1[Results`…]' was not provided``. 7.0.0 fixes it;
[CHANGELOG.md](CHANGELOG.md) has the details.

What Native AOT needs from you is a `JsonSerializerContext` that covers the request, response and error types, as in
the [Quick Start](#quick-start):

```csharp
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Todo))]
[JsonSerializable(typeof(CreateTodoRequest))]
[JsonSerializable(typeof(ProblemDetails))]
[JsonSerializable(typeof(HttpValidationProblemDetails))]
internal sealed partial class AppJsonContext : JsonSerializerContext;
```

Register it with the builder. `WithCamelCase()` and `WithIgnoreNulls()` set the same options at run time instead of
on the context:

```csharp
builder.Services.AddErrorOrEndpoints()
    .UseJsonContext<AppJsonContext>()
    .WithCamelCase()
    .WithIgnoreNulls();
```

The generator checks the context while you build:

| Diagnostic | Severity | When                                                                                               |
|------------|----------|----------------------------------------------------------------------------------------------------|
| EOE026     | Error    | `PublishAot=true`, an endpoint reads a JSON body and the project has no `JsonSerializerContext` at all |
| EOE007     | Error    | a body or response type of an endpoint is missing from every `[JsonSerializable]` context           |
| EOE036     | Warning  | the context lacks `ProblemDetails` or `HttpValidationProblemDetails`, which every error response uses |
| EOE025     | Warning  | the context sets no camelCase naming policy                                                          |

The generator cannot write the context for you: System.Text.Json's source generator does not see what another
generator emits, so the context has to be in your source. Working setup:
[`AppJsonSerializerContext.cs`](samples/ErrorOrX.Samples.Api/AppJsonSerializerContext.cs) +
[`Program.cs`](samples/ErrorOrX.Samples.Api/Program.cs); CI publishes that sample as Native AOT and sends it requests
on every push ([`aot-publish.yml`](.github/workflows/aot-publish.yml)).

## Analyzers (36 Diagnostics)

| Category   | Diagnostics                    | Examples                                                                |
|------------|--------------------------------|-------------------------------------------------------------------------|
| Core       | EOE001-006                     | Invalid return type, non-static handler, unbound route param            |
| Binding    | EOE008-021                     | Multiple body sources, invalid `[FromRoute]` type, ambiguous binding    |
| Results    | EOE022-024                     | Too many result types, unknown error factory, undocumented interface    |
| AOT/JSON   | EOE007, EOE025-026, EOE034, EOE036 | Not AOT-serializable, missing camelCase, missing context, validation reflection |
| Versioning | EOE027-031                     | Version-neutral conflict, undeclared version, invalid format            |
| Naming     | EOE032-033                     | Duplicate route binding, non-PascalCase handler                         |
| Usage      | EOE037                         | `ErrorOr<T>.Value` (the union's case) read outside a pattern (in `ErrorOrX`) |

Source: [`Descriptors.*.cs`](src/ErrorOrX.Generators/Analyzers/) and [`UnionDescriptors.cs`](src/ErrorOrX.Analyzers/UnionDescriptors.cs). Diagnostics-in-action walkthrough:
[`samples/ErrorOrX.Samples.Diagnostics/README.md`](samples/ErrorOrX.Samples.Diagnostics/README.md).

## Packages

| Package               | Target in 7.0.0  | Target in 5.4.3         | Description                                     |
|-----------------------|------------------|-------------------------|-------------------------------------------------|
| `ErrorOrX.Generators` | `netstandard2.0` | `netstandard2.0`        | Source generator (pulls in `ErrorOrX`)          |
| `ErrorOrX`            | `net11.0`        | `net10.0`               | Runtime library + bundled `EOE037` analyzer     |

## Changelog

See [CHANGELOG.md](CHANGELOG.md).
