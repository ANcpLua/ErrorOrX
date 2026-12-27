# Changelog

All notable changes to this project are documented in this file.

## [Unreleased]

## [7.3.4] - 2026-12-27

### Changed

- Builds with `ANcpLua.NET.Sdk` 7 and turns `ANcpLua.Ward` on; it found nothing in the runtime library or the
  generator. API and generated code are those of 7.3.3.

## [7.3.3] - 2026-12-27

### Fixed

- Qualified `ConfigureHttpJsonOptions` calls in generated `ErrorOrEndpointOptions.g.cs` via
  `global::Microsoft.Extensions.DependencyInjection.HttpJsonServiceExtensions.ConfigureHttpJsonOptions`,
  fixing `CS1061` in consumer projects with `<ImplicitUsings>disable</ImplicitUsings>`.
- Upgraded `GeneratorResult.Compiles()` in `ErrorOrX.Generators.Tests` to run Roslyn's compiler over
  the generator's updated compilation (`RunGeneratorsAndUpdateCompilation`) rather than checking only
  generator diagnostics, verifying emitted C# across the generator test suite.

## [7.3.2] - 2026-12-27

### Changed

- Removed `ANcpLua.Fprog.Analyzers` (and its `[Fprog.FunctionalCore]` markers) and switched Ward off
  (`<Ward>off</Ward>`) while Ward 1.0 merges the Fprog rules; compiler union exhaustiveness (CS8509) and
  `ref effects --pure` purity gates remain active.

## [7.3.1] - 2026-12-27

### Changed

- Removed `ANcpLua.Roslyn.Utilities.Sources` and `ANcpLua.Roslyn.Utilities.Testing` dependencies from `ErrorOrX`.
  `ErrorOrX.Generators` now carries only the minimal modernized helpers and `netstandard2.0` polyfills it actually
  uses (`EquatableArray`, `DiagnosticFlow`, `RoslynExtensions`, `StringExtensions`, `PipelineExtensions`,
  `CompilerPolyfills`) with byte-for-byte identical generated output, and `ErrorOrX.Generators.Tests` uses plain
  in-repo generator, analyzer, and `.NET 11` runtime reference helpers.
- Hardened the endpoint generator, OpenAPI emitter, and `EOE037` analyzer, and enforced `ref effects --pure`
  on `ErrorOrX` and the pure generator core.

## [7.3.0] - 2026-12-14

### Changed

- Raise `ANcpLua.NET.Sdk` / `ANcpLua.NET.Sdk.Web` `4.1.0` -> `5.0.0`, which brings the shared rule set: one
  decision per rule for the compiler, the .NET analyzers and Rider's inspections. The gate runs
  `ref warnings --gate` on it, locally and in the new `warnings.yml`, which `nuget-publish.yml` calls before it
  publishes. `ref` (RefTrace 0.17.1) and `jb` (2026.3.1) are pinned in `dotnet-tools.json`.
- Move to `ANcpLua.NET.Sdk` `6.0.0`, an additional MSBuild SDK: every project is on `Microsoft.NET.Sdk` or
  `Microsoft.NET.Sdk.Web`, `Directory.Build.props` names `ANcpLua.NET.Sdk` once, and `global.json` pins it alone
  (the `ANcpLua.NET.Sdk.Web` pin is gone). What 5.x added and this repository uses is declared here now:
  ANcpLua.Analyzers `3.2.0` and Microsoft.CodeAnalysis.BannedApiAnalyzers `5.6.0` with the SDK's banned-API list
  (`BannedSymbols.txt`) in `Directory.Build.targets`, AwesomeAssertions `9.6.0` and the ASP.NET Core packages at
  `11.0.1` in `Version.props`, and the global usings `System.Text`, `System.Globalization` and
  `System.Diagnostics.CodeAnalysis` in `Directory.Build.props`. `sdk-hardening.yml` checks that the SDK reaches every
  project instead of flagging projects on `Microsoft.NET.Sdk`.
- Move to `ANcpLua.NET.Sdk` `6.2.1`, which ships Microsoft.CodeAnalysis.BannedApiAnalyzers with its banned-API list
  again: the repository's own `BannedSymbols.txt` and package reference are gone (the list repeated 38 entries,
  RS0031).
- `samples/ErrorOrX.Samples.Diagnostics`, which fails to build on purpose, has a solution of its own
  (`samples/ErrorOrX.Samples.Diagnostics.slnx`) and is no longer listed in `ErrorOrX.slnx`.
- `ErrorOrX.Generators` package: an empty `lib/net11.0/_._` stands beside the `net11.0` dependency group, as NuGet
  asks for a package without assemblies (NU5128), and the generator assembly no longer contains the unused
  `DataReaderExtensions` helpers of ANcpLua.Roslyn.Utilities.Sources.
- The generator tests no longer use Verify.XunitV3. From v33 (2026-12) Verify fails every build that does not
  declare a sponsorship, an exemption that lapses after at most 12 months, or an opt-out, and the tests only
  compared generator output with approved text files. `tests/ErrorOrX.Generators.Tests/Snapshot.cs` does that now;
  the 75 snapshots were rewritten in its plain format from the output that matched the approved Verify files,
  with the same 210 generated sources and 54 diagnostics.
- `dotnet-stryker` is gone from `dotnet-tools.json`: the mutation test project and its `stryker-config.json` were
  removed on 2026-01-25 and nothing ran the tool since.

### Fixed

- The OpenAPI document lacked two kinds of handler parameters (measured 2026-12-14 in a consumer on ErrorOrX 7.2.0):
  the members of an `[AsParameters]` type appeared as no parameters, and an `IFormFile` endpoint showed
  `multipart/form-data` with an empty schema. The operation transformer of `AddErrorOrOpenApi()` now reads the binding
  the generator emits the invoker from (`ErrorOrEndpointGenerator.BindParameters`) instead of re-deriving part of it,
  and describes them as ASP.NET Core 11.0.1 describes the same minimal API handlers (compared on 2026-12-14):
  - The constructor parameters and settable properties of an `[AsParameters]` type are query, route or header
    parameters with their schema; one without a default that is not nullable is required, and a property's
    initializer is no default.
  - `IFormFile` is a `type: string, format: binary` property named after the parameter in an object schema under the
    request body's `multipart/form-data` content, listed in `required` unless it is nullable. `IFormFileCollection`
    and `IReadOnlyList<IFormFile>` (both read from `form.Files`; ASP.NET Core describes the latter as a JSON body) are
    arrays of it, and `[FromForm]` values and the constructor parameters of a `[FromForm]` record are properties
    beside them. Without files the same schema also goes under `application/x-www-form-urlencoded`.
  - Query and header collections of primitives (`int[]`, `HashSet<int>`) are arrays and `TryParse` types strings;
    earlier documents left both out. A path parameter is spelled as in the route template.
  - Not described: a `[FromForm]` class without a public constructor with parameters, `IFormCollection`,
    `BindAsync` and `IBindableFromHttpContext` types, and default values. Numbers keep their single `type`, where
    ASP.NET Core writes `["integer", "string"]` with a pattern, and `[FromForm]` record fields keep the parameter's
    spelling (`Title`), where ASP.NET Core's schema uses the JSON name (`title`); form lookup ignores case.
- `BindingCodeEmitter.BuildArgumentExpression` had a branch for service parameters inside its route branch that
  could not run. It is removed; the generated code is the same.

## [7.2.0] - 2026-12-09

### Changed

- Raise `global.json` SDK version to `11.0.101` and remove the `case null: break;` workaround for dotnet/roslyn 85809 in
  `ErrorOr<T>` switch statements (`Switch`, `SwitchAsync`, `SwitchFirst`, `SwitchFirstAsync`, `ElseDo`, `ElseDoAsync`,
  `ThenDo`, `ThenDoAsync`), throwing directly in `case null:` (fixed in SDK 11.0.101, verified 2026-12-09).
- Raise `ANcpLua.NET.Sdk` / `ANcpLua.NET.Sdk.Web` `4.0.2` -> `4.1.0` (bringing `.NET 11.0.1` ASP.NET Core / runtime
  packages and `Microsoft.CodeAnalysis.NetAnalyzers` `11.0.101`), `ANcpLua.Roslyn.Utilities` `5.0.1` -> `5.1.0`, and
  `Microsoft.SourceLink.GitHub` `11.0.100` -> `11.0.101`.

## [7.1.0] - 2026-12-08

### Added

- **AOT-safe enum parameter binding** across route, query, header, form, and query/header/form collections (`Enum.TryParse<TEnum>(raw, ignoreCase: true, out var parsed)`), plus OpenAPI string-schema extraction for enum query parameters.
- **C# default values honored on query, header, form, and route parameters** (including non-nullable value types, enums, strings, and optional route templates such as `{id:int?}` and `{slug?}`).
- **Optional/nullable DI services and richer keyed services:** `T?` and defaulted `[FromServices]` / `[FromKeyedServices]` parameters resolve via `GetService<T>` / `GetKeyedService<T>` instead of throwing; keyed service keys now format escaped strings, enums, and `typeof(...)` keys properly.
- **`[FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow | Disallow)]`** support alongside `[AllowEmptyBody]`, plus support for value-type (`struct`) and nullable value-type (`T?`) JSON request bodies (including JSON `null`).
- **Handler-level `[ReturnsError(...)]` attributes** are now read directly on endpoint handler methods (matching the runtime guidance message), and `[ReturnsError(int statusCode, string errorCode)]` propagates 4xx/5xx HTTP status codes into OpenAPI metadata.
- **`HashSet<T>`, nullable array (`T[]?`), and `[FromForm]` collection** parameter binding.

### Fixed

- **Chunked/HTTP2 JSON request bodies rejected with 400.** Body binding now checks `ContentLength == 0` and `IHttpRequestBodyDetectionFeature.CanHaveBody` via `HasEmptyRequestBody(ctx)` instead of `ContentLength is null or 0`, fixing `HttpClient.PostAsJsonAsync` and `Transfer-Encoding: chunked` requests on both required and optional JSON bodies.
- **`[FromForm]` endpoints rejected `application/x-www-form-urlencoded` with 415.** `AcceptsMetadata` for non-file form endpoints now declares both `multipart/form-data` and `application/x-www-form-urlencoded`.
- **Cross-file error inference threw `ArgumentException` (`Syntax node is not within syntax tree`).** Error inference now switches to the target `SyntaxTree`'s `SemanticModel` when walking same-assembly helpers in other source files.
- **Recursive `[AsParameters]` propagation.** `HasBodyParam`, `HasFormParams`, `HasBodyOrFormBinding`, `HasBindAsyncParam`, `HasParameterValidation`, `AcceptsMetadata`, AOT/BCL validation, `ValidationResolverEmitter`, and JSON context collection now walk `[AsParameters]` children and init properties (and strip trailing `?` from `typeof(...)` and `[JsonSerializable]` entries).
- **Header and Form custom `TryParse` binding.** `[FromHeader]` and `[FromForm]` (including form DTO children) now forward `CustomBindingMethod` (`TryParse` / `TryParseWithFormat`) instead of emitting `if (!false)`, and `DetectCustomBinding` unwraps nullable value types (`T?`).
- **SSE OpenAPI metadata and analyzer false positives.** SSE endpoints now emit error `ProducesResponseTypeMetadata` (400/401/403/404/429/500) alongside `200 text/event-stream`, unwrap `SseItemTypeFqn` in `CollectSerializableTypes` (eliminating false-positive `EOE007`), and skip `EOE022` arity warnings.
- **Fallback OpenAPI metadata and `[ProducesError(400/500)]` dispatch.** Fallback endpoints (`ResultsUnionTypeBuilder.BuildFallbackResult`) now include inferred `Error.Custom(...)` 4xx/5xx status codes (positional and named arguments), `415` when body/form bound, and `500`; `[ProducesError(400/500)]` endpoints now route through `ToProblem(failure.Errors)` instead of throwing `InvalidOperationException` in an empty `Fail` switch.
- **Null guards on optional/allow-empty validated body parameters** in both BCL and AOT validation paths.

## [7.0.0] - 2026-12-08

### Breaking

- **`ErrorOr<TValue>` is a C# 15 union**, `public readonly union ErrorOr<TValue>(Success<TValue>, Failure)`, instead
  of a `readonly record struct`. The new case types are `Success<TValue>` (the value, never null) and `Failure` (one
  or more errors, not generic, so a failure passes between `ErrorOr` types unchanged). Match the cases with a
  `switch`; implicit conversions from a value, an `Error` and an `Error[]` stay.
- **`Value` is the union's case, the success value is `SuccessValue`.** A union generates `object? Value` (the case it
  holds), and a member of the same name is CS0102. Code that read `result.Value` as `TValue` fails to compile where a
  `TValue` is required, but compiles where `object` is accepted (`Console.WriteLine`, `Should().Be(...)`,
  `TypedResults.Ok(...)`) and then works on the case record. EOE037 (below) reports those reads.
- **`IErrorOr` and `IErrorOr<TValue>` are removed.** A boxed `ErrorOr<T>` is an `IUnion` whose `Value` is
  `Success<T>` or the non-generic `Failure`: `if (boxed is IUnion { Value: Failure failure })`.
- **`new ErrorOr<T>()` no longer throws.** A union constructor must chain to a generated one (CS9375), so it holds no
  case like `default(ErrorOr<T>)`; every member except `Equals`, `GetHashCode` and `ToString` throws
  `InvalidOperationException` on first use.
- **`Error.Metadata` is `ImmutableSortedDictionary<string, object>?`** in ordinal key order, instead of
  `IReadOnlyDictionary<string, object>?` (it still implements that interface).
- **Generated endpoints need the 7.0.0 runtime.** They match `Success<T>` and `Failure`; `ErrorOrX.Generators` and
  `ErrorOrX` ship together.
- **Removed unused/redundant runtime APIs:**
  - `ErrorOrFactory` (`From(TValue)`, `From<TValue>(Error)`, `From<TValue>(IReadOnlyList<Error>)`) — use implicit
    conversions, `new Success<TValue>(...)`, `new Failure(...)`, or `.ToErrorOr()`.
  - `EmptyBodyBehavior` — never referenced by the runtime or generator (`[AllowEmptyBody]` stays).
  - `EndpointMetadataAttribute` — parsed into an unread bag and never emitted to endpoint metadata.
  - `ErrorOrExtensions.ToErrorOr<TValue>(this Error[] errors)` — redundant with
    `ToErrorOr<TValue>(this IReadOnlyList<Error> errors)` (`Error[]` implements `IReadOnlyList<Error>`).
- **Removed diagnostic `EOE035` (`Descriptors.JsonContextMissingCamelCase`).** It was an unused duplicate of `EOE025`;
  the generator has always reported `EOE025` for missing camelCase naming policy.

### Added

- **EOE037** (warning, `ErrorOr.Usage`, shipped inside `ErrorOrX` via `ErrorOrX.Analyzers.dll`): a read of
  `ErrorOr<T>.Value` outside a pattern. The union's `Value` is the case (`Success<T>` or `Failure`) as `object`, so a
  6.x read compiles where `object` is accepted and passes the case record on. Shipping it with the runtime package
  ensures both runtime-only `ErrorOrX` consumers and `ErrorOrX.Generators` consumers (via the transitive `ErrorOrX`
  dependency, without duplicate registration) receive the warning. The message points to `SuccessValue` or a switch
  over `Success<T>` and `Failure`. Property patterns (`{ Value: Failure }`), `Value` as the input of `is` or `switch`,
  compiler-generated operations, `nameof` and the union's own members are not reported.

### Fixed

- **Native AOT: every generated endpoint failed at run time; 6.0.0 is affected.** `MapErrorOrEndpoints` mapped each
  endpoint with `MapGet(pattern, (Delegate)Invoke_EpN)`. ASP.NET Core's Request Delegate Generator does not intercept a
  call that another generator emits, so `RequestDelegateFactory` built the endpoints by reflection at run time, and the
  `[UnconditionalSuppressMessage]` for IL2026 and IL3050 on `MapErrorOrEndpoints` hid the publish warnings that would
  have said so. With 6.0.0 a Native AOT publish had 0 IL warnings, then every request answered 500 with
  ``NotSupportedException: JsonTypeInfo metadata for type 'Task`1[Results`…]' was not provided``, or the app failed at
  startup when middleware such as authorization listed the endpoints (measured 2026-12-07, SDK 11.0.100). Endpoints
  are now mapped through the `RequestDelegate` overloads, which need no reflection; the generated wrapper writes the
  typed result with `IResult.ExecuteAsync`, the suppression is gone, and the wrapper's `MethodInfo` is endpoint
  metadata so the endpoints stay in the OpenAPI document. CI now runs the published sample binary and checks its
  status codes.
- OpenAPI response metadata no longer relies on `RequestDelegateFactory` reading the `Results<...>` union: a response
  without a body (204, or 200/201 from `Result.Success`/`Result.Created`) is declared as `typeof(void)`, which
  ApiExplorer keeps (it dropped the untyped entry), 400 names the union's 400 member (`ProblemDetails` where no
  validation is possible, instead of an `anyOf` that also listed `HttpValidationProblemDetails`), and an SSE stream is
  `SseItem<T>`.
- `Error.GetHashCode` hashed metadata in insertion order, so two equal errors whose metadata was added in a different
  order hashed differently and `HashSet<Error>` or dictionary lookups missed them (6.0.0: `Equals` true, hashes
  1764327225 and 657074707). Metadata is held in ordinal key order, so ProblemDetails extensions also come out in
  that order.

### Changed

- **Collapsed generated `Invoke_EpN` + `Invoke_EpN_Core` wrapper pair into a single `Invoke_EpN(HttpContext ctx)`
  `RequestDelegate`.** After mapping directly to `RequestDelegate` overloads, nothing inspected `Invoke_EpN_Core`;
  compile-time `Results<...>` checking now lives on the typed local functions (`BindFail`/`BindFail415`/`Fail`) and
  `httpResult` switch expression inside `Invoke_EpN`. Synchronous endpoints return `ExecuteAsync(ctx)` directly with no
  async state machine or `Task.FromResult<Results<...>>` allocation, and async endpoints run one state machine instead
  of two.
- **`ErrorOrX` no longer pulls `Microsoft.AspNetCore.App`.** `ErrorOrX.dll` has zero ASP.NET Core assembly references
  (only `System.Collections`, `System.Collections.Immutable`, `System.Linq`, `System.Runtime`), so non-web projects can
  reference `ErrorOrX` without bringing in the ASP.NET Core shared framework.
- Generated invokers match the union in one switch expression with arms for `Failure`, `Success<T>` and `null`, so
  the consumer's compiler checks completeness (CS8509). The failure handling moved into a static local function
  `Fail`; the unreachable `Errors.Count is 0` guard is gone from both `Fail` and `ToProblem` because a `Failure` cannot
  be empty. A handler that returns `default(ErrorOr<T>)` throws `InvalidOperationException` naming the handler.
- Equality is declared on the union body (a union adds none): equal cases are equal, `Failure` compares its errors in
  order, `default` equals `default`. Hash codes differ from 6.0.0.
- ANcpLua.Fprog.Analyzers 0.16.0 runs on every project (`PrivateAssets="all"`, no package dependency): its union rules
  FP0404, FP0501, FP0502 and FP0503 fail the build on a misused match over `ErrorOr<T>`, and `Error`, `ErrorType` and
  the result markers are marked `[Fprog.FunctionalCore]`.
- The README Quick Start includes a `JsonSerializerContext` and publishes as Native AOT as printed; its Native AOT
  section explains EOE026, EOE007, EOE036 and EOE025.
- Runtime switch statements end with `case null: break;` and throw after the switch: the SDK 11.0.100 compiler emits
  invalid IL for a switch statement that names every case and `null` in a Release build (`InvalidProgramException`;
  async methods too when runtime async is on). That is dotnet/roslyn 85809, expected to be fixed in SDK 11.0.101, after
  which the workaround can go.

## [6.0.0] - 2026-12-07

### Breaking

- **Requires .NET 11.** The `ErrorOrX` runtime targets `net11.0` instead of `net10.0`, so consuming projects need the
  .NET 11 SDK and `net11.0`. .NET 10 projects stay on 5.4.3.

### Changed

- Move to .NET 11 (`net11.0`, SDK `11.0.100`), `ANcpLua.NET.Sdk` / `ANcpLua.NET.Sdk.Web` `3.4.51` -> `4.0.1`,
  `Microsoft.CodeAnalysis.*` `5.9.0` -> `5.12.0`, `ANcpLua.Roslyn.Utilities` `3.0.2` -> `5.0.1`, and
  `Microsoft.SourceLink.GitHub` `10.0.400` -> `11.0.100`. Drop root `<LangVersion>preview</LangVersion>` so `net11.0`
  uses C# 15 by default; generator stays on `netstandard2.0` with `<LangVersion>latest</LangVersion>`.
- Update `ValidationResolverEmitter` and generated invoker validation to the stable .NET 11
  `Microsoft.Extensions.Validation` 11.0.0 interfaces (`IValidatableTypeInfo`, `IValidatablePropertyInfo`,
  `IValidatableParameterInfo`, `ValidationError`, `ValidateContext.ServiceProvider` / `AddValidationError`) with
  strongly typed direct property getters (zero reflection) and drop obsolete `ASP0029` pragma suppressions.

### Fixed

- `OpenApiTransformers.g.cs` (and with it `AddErrorOrOpenApi()`) is generated only when the project references
  `Microsoft.AspNetCore.OpenApi`. Before, a web project without that package failed to build on the generated file.
- README Quick Start is a complete app that builds and runs as printed (`AddErrorOrEndpoints()`, service
  registration, `[ReturnsError]`), and the README states which package version targets which .NET.
- Sample API: `TodoService` and `OrderService` are thread-safe singletons seeded with fixed IDs, so `GET` by id finds
  seeded and newly created items (scoped registration returned 404 for every id). Sample README corrected
  (`Updated` is 204, file list, 404 body, generated file layout).
- `.github/workflows/aot-publish.yml`: resolve `Version` and `MicrosoftAspNetCoreOpenApiVersion` via
  `dotnet msbuild -getProperty:...` instead of raw XML parsing `Version.props` (which returned the unexpanded literal
  `$(DotNetRuntimeVersion)` and failed sample restore with `NU1015`), and update sample TFM to `net11.0`.

## [5.4.3] - 2026-10-19

### Changed

- ANcpLua.NET.Sdk / ANcpLua.NET.Sdk.Web 3.4.49 -> 3.4.51 (ANcpLua.Analyzers 2.1.5 -> 2.1.8 from the SDK) and
  .NET SDK 10.0.400 -> 10.0.402. The unused `ANcpLua.NET.Sdk.Test` msbuild-sdk pin is gone (no project uses
  it); `sdk-hardening.yml` no longer freshness-checks it.
- ANcpLua.Roslyn.Utilities (Sources compiled into the generator, Testing for the generator tests) 2.2.48 -> 3.0.1.
- Every literal package version in `Version.props` carries a `renovate: datasource=nuget` annotation, so the
  shared custom manager can update them.

### Removed

- Suppressions for analyzer IDs that no longer exist since ANcpLua.Analyzers 2.0 (they suppressed nothing):
  `AL0017`/`AL0018` (`Directory.Build.props`), `AL0014`/`AL0025`/`AL0039` (Diagnostics sample),
  `AL0039` (generator tests) and `AL0140` (generator; the rule was removed without a successor).
- Configuration that repeated ANcpLua.NET.Sdk defaults: `Nullable`/`ImplicitUsings` in `Directory.Build.props`
  and the Diagnostics sample, `AL1701`/`AL1702 = warning` in `.editorconfig`. Evaluated properties are unchanged.
- The `.editorconfig` section for `ErrorOrX.Generators/Polyfills.cs`, a file deleted long ago.
- The `Microsoft.Sbom.Targets` `PackageVersion Update` and its `MicrosoftSbomTargetsVersion` property: the Update
  matched no item (evaluated PackageVersion/PackageReference/GlobalPackageReference items are identical without it).

### Fixed

- Docs named the retired ANcpLua.Analyzers IDs AL0094/AL0095/AL0101/AL0102 as successors of the old EOE034-EOE038
  checks; they now name AL1406/AL1407/AL1408/AL1409 (`Descriptors.cs`, Diagnostics sample README).

## [5.4.2] - 2026-10-14

### Changed

- ANcpLua.NET.Sdk 3.4.48: ANcpLua.Analyzers 2.1.4 (AL1012 no longer fires on `using` declarations) now comes
  from the SDK; the local 2.0.2 analyzer override is gone.
- ASP.NET Core packages (OpenApi, TestHost, Mvc.Testing) follow the runtime servicing line 10.0.13. The
  Microsoft.OpenApi 2.9.0 pin is gone: OpenApi 10.0.13 requires a patched Microsoft.OpenApi (>= 2.12.2).

### Security

- System.Security.Cryptography.Pkcs pinned to the runtime line (GHSA-2fmv-rv2c-59x7, GHSA-846f-f764-76mx),
  pulled through NuGet.Packaging by the generator tests.

## [5.4.1] - 2026-10-13

### Fixed

- Output-stage diagnostics now point at the offending declaration instead of `Location.None`:
  EOE004 (duplicate route, at the second handler), EOE007 / EOE026 (type missing from JSON context, at the
  first handler that needs the type), EOE022 (too many result types), EOE025 / EOE036 (at the user's
  `JsonSerializerContext`), EOE030 (unversioned handler). `EndpointDescriptor` and `JsonContextInfo` carry a
  cache-safe `LocationInfo` snapshot (ANcpLua.Roslyn.Utilities 2.2.30+) captured in the transform stage and
  converted back with `LocationInfo.ToLocation()` in the output stage, so incremental caching is unaffected
  (covered by `DiagnosticLocationTests` and the existing `GeneratorCachingTests`).

### Changed

- Dependency bumps (consolidates dependabot/renovate PRs #201, #204, #208, #211, #212; #193 and #194 were
  superseded): ANcpLua.Roslyn.Utilities 2.2.29 -> 2.2.42, Meziantou.Analyzer 3.0.117 -> 3.0.172,
  Verify.XunitV3 31.20.0 -> 31.24.2, xunit.v3.mtp-v2 3.2.2 -> 4.0.0, actions/setup-dotnet v5 -> v6.0.0.
- Transitive pins raised to the floors required by ANcpLua.Roslyn.Utilities.Testing 2.2.42 (NU1109 under
  `CentralPackageTransitivePinningEnabled`): Microsoft.CodeAnalysis.* 5.3.0 -> 5.6.0 (the generator now
  requires a Roslyn 5.6+ host compiler; .NET SDK 10.0.400 ships 5.9), Microsoft.CodeAnalysis.*.Testing
  1.1.3 -> 1.1.4, Microsoft.AspNetCore.Mvc.Testing/TestHost 10.0.8 -> 10.0.10.
- Follow-up sweep to current latest: ANcpLua.Roslyn.Utilities 2.2.45, Meziantou.Analyzer 3.0.190,
  Verify.XunitV3 32.0.0, Microsoft.CodeAnalysis.* 5.9.0, Microsoft.AspNetCore.Mvc.Testing/TestHost 10.0.11.
- ANcpLua.Roslyn.Utilities (and .Sources, .Testing) 2.2.45 -> 2.2.48, which restores the
  `Dictionary<TKey, TValue>` helper overloads 2.2.47 dropped; supersedes dependabot #223.
- One Verify snapshot re-accepted: Verify 31.24 now compares the trailing newline strictly
  (`GeneratorCachingTests.Generator_Emits_Shared_Attributes_File`); generated content is unchanged.

## [5.4.0] - 2026-06-03

### Added

- **AOT-safe validation via source-generated `ValidatableTypeInfo`.** When a .NET 10 consumer references
  `Microsoft.Extensions.Validation`, generated endpoints validate DTO/`[AsParameters]` parameters through the
  source-generated `{Type}_TypeInfo.Instance.ValidateAsync` path (`ValidateContext` → `ValidationErrors` →
  `TypedResults.ValidationProblem`) instead of `Validator.TryValidateObject`. A generated
  `ErrorOrValidatableInfoResolver : IValidatableInfoResolver` bridges the DTO types to the .NET 10 validation
  infrastructure, which otherwise cannot see them behind the `Invoke_EpN(HttpContext)` wrappers. Without the
  package the existing reflection path is emitted unchanged (full backward compatibility, zero snapshot churn).
- The generated validation code is **Native-AOT-clean (0 IL2026/IL3xxx)**, mirroring .NET 10's own validation
  generator: the per-endpoint `ValidateContext` uses the trim-safe 4-arg
  `ValidationContext(instance, displayName, serviceProvider, items)` constructor (the 3-arg overload is
  `[RequiresUnreferencedCode]`), and `ValidatablePropertyInfo.GetValidationAttributes()` recovers attributes at
  runtime from a `[DynamicallyAccessedMembers]`-rooted `Type` via an emitted file-scoped cache instead of
  constructing attribute instances (`new MinLengthAttribute(1)` calls a `[RequiresUnreferencedCode]` ctor).

### Changed

- **`EOE034` now fires per parameter, not per compilation.** It is suppressed only for parameters actually
  validated through the AOT path (source-generated validatable properties), and still fires for any parameter
  that falls to reflection — e.g. `[Required]` on a primitive, or an `IValidatableObject` with no attributed
  properties — even when `Microsoft.Extensions.Validation` is referenced.
- **CI `aot-publish` is now a gate, not a smoke test**: it fails on any trim/AOT `ILxxxx` warning from a Native
  AOT publish, so a generated endpoint slipping onto the reflection `RequestDelegateFactory` path can no longer
  pass silently.
- **Dependencies**
  - `ANcpLua.Analyzers` 2.0.1 → 2.0.2 (gates AL1204-AL1219 to projects referencing ANcpLua.Roslyn.Utilities,
    removing false positives)
  - `ANcpLua.Roslyn.Utilities` (`.Sources`/`.Testing`) 2.2.23 → 2.2.26 (allocation-free `EscapeCSharpString`,
    added string helpers, dropped unused `Microsoft.Bcl.AsyncInterfaces`)
  - `Meziantou.Analyzer` 3.0.97 → 3.0.98 (per-compilation symbol caching)
  - `Verify.XunitV3` 31.18.0 → 31.19.0

### Known limitations

- DataAnnotations attributes whose constructors are `[RequiresUnreferencedCode]` — `[MinLength]`, `[MaxLength]`,
  `[Length]` (they reflect for a `Count` property on non-`ICollection` types) — still surface IL2026 under
  `PublishAot`. This is a BCL limitation independent of ErrorOrX; the same warning appears under .NET 10's own
  validation. For Native AOT, validate collection size in the handler instead. The `ErrorOrX.Samples.Api` sample
  uses the AOT-clean attribute set to demonstrate this.

## [5.3.0] - 2026-06-02

### Changed

- Emitter-internals refactors on top of 5.2.0 (Append-form `{{ }}` escaping cleanup, MA0028 silencing) with no
  generated-output change. Published to NuGet from `main`; reconciled with git tag `v5.3.0` and a GitHub release
  after the fact.

## [5.2.0] - 2026-06-02

### Added

- **`[AsParameters]` public property/init binding** — `[AsParameters]` now discovers and binds public
  properties (not just constructor parameters) on DTOs and records, enabling parameter expansion over
  `{ get; init; }` members.

### Changed

- Removed experimental default-value optionality handling (`DefaultValueExpression` + `FormatDefaultValue`) that
  was deferred out of scope.

## [5.1.1] - 2026-06-02

### Fixed

- **Removed `ANcpLua.Roslyn.Utilities` from the runtime `ErrorOrX` package.** It was used only for a single
  `Guard.NotNull` helper but pulled `Microsoft.CodeAnalysis.CSharp` into every consumer's transitive closure
  (conflicting with consumers on their own Roslyn version). Replaced with an internal minimal `Guard.NotNull`;
  the runtime package now declares ZERO NuGet dependencies (framework reference only).

## [5.1.0] - 2026-05-29

### Changed

- **Dependencies**: `Verify.XunitV3` 31.17.0 → 31.18.0; `Meziantou.Analyzer` 3.0.93 → 3.0.97;
  `ANcpLua.Roslyn.Utilities` 2.2.22 → 2.2.23; SDK / GitHub Actions infrastructure bumps.

### Fixed

- RCS1001 brace sweep; `default(ErrorOr<T>)` guard test additions; dependency alignment across ANcpLua.NET.Sdk.

## [5.0.0] - 2026-05-28

### BREAKING

- **`default(ErrorOr<T>).IsError / .Errors / .Value / .FirstError` now throw `InvalidOperationException`**
  instead of silently reporting success. Equality and `GetHashCode` tolerate the default state for
  dictionary/set safety.

### Added

- **HTTP verb attributes `[Head]`, `[Options]`, `[Trace]`** generate endpoints via
  `MapMethods(route, new[] { "VERB" }, (Delegate)Invoke_EpN)` (ASP.NET Core has no `MapHead`/`MapOptions`/
  `MapTrace` overloads); the `(Delegate)` cast is preserved for OpenAPI visibility.

### Fixed

- **Silent-fallback audit** (all eliminated): empty-`Errors` and unmapped-`ErrorType` default arms now throw
  `InvalidOperationException` with handler FQN + Error.Type/.Code instead of silently returning
  `InternalServerError`; unclassified parameters now raise `EOE021` (Error) instead of falling through to
  `GetRequiredService`; `ErrorMapping.Get` throws on unknown error names; auto-emitted `ErrorOrJsonContext` now
  sets CamelCase + WhenWritingNull; header-collection items mirror query binding (non-empty + unparseable →
  BindFail instead of silent drop).
- **Middleware emission**: `[DisableCors]` emits `WithMetadata(new DisableCorsAttribute())` (was the
  non-existent `.DisableCors()` → CS1061); dead parameterless `.RequireRateLimiting()` branch removed.

### Changed

- Diagnostic severity: `EOE022` Info → Warning; `EOE030` Info → Warning.
- `ErrorOrX.Generators` + `ErrorOrX.Integration.Tests` switched to `ANcpLua.NET.Sdk`.
- Removed `ANcpLuaAnalyzersVersion` and `AwesomeAssertionsVersion` pins from `Version.props` (SDK is the source).
- `.editorconfig` stripped of `AL00xx` dual-ID overrides (`ANcpLua.Analyzers` 2.0.x emits `AL1xxx` only).

## [4.0.0] - 2026-05-25

### BREAKING

- **Diagnostic ID renumber to close the EOE034-038 gap.** The five AOT-hostile-call-site diagnostics
  (EOE034 Activator.CreateInstance, EOE035 Type.GetType, EOE036 reflection-over-members, EOE037
  Expression.Compile, EOE038 'dynamic') were removed in 3.x because they duplicated
  ANcpLua.Analyzers' AL0094/AL0095/AL0101/AL0102. v4.0.0 reclaims those IDs for the JSON-context
  diagnostics that used to live at EOE039-EOE041:

  | Old ID | New ID | Concern                                              |
  |--------|--------|------------------------------------------------------|
  | EOE039 | EOE034 | DataAnnotations validation uses reflection           |
  | EOE040 | EOE035 | JsonSerializerContext missing CamelCase              |
  | EOE041 | EOE036 | JsonSerializerContext missing ProblemDetails/error types |

  The active diagnostic surface is now contiguous `EOE001-EOE036`. Variable names
  (`ValidationUsesReflection`, `JsonContextMissingCamelCase`, `JsonContextMissingProblemDetails`)
  are unchanged — only the string ID portion of the descriptor moved.

  **Consumer impact**: any `#pragma warning disable EOE039`, `EOE040`, or `EOE041` in your code
  now suppresses nothing. Update those pragmas to the new IDs above. EOE001-EOE033 are unchanged.

- **EOE015 behavior change carried forward from 3.x unshipped**: severity Error → Warning,
  detection target changed from "anonymous type in ErrorOr<T> signature" (unreachable per C#
  spec) to "ErrorOr<object> / ErrorOr<dynamic> return". Suppress with `#pragma warning disable
  EOE015` if you intentionally use object-typed payloads with a registered JsonSerializerContext.

### Added

- **`ErrorOrContext.HasValidationNeeds(IParameterSymbol)`** — public predicate shared between
  the analyzer and the generator pipeline. Catches both `[Required]` directly on the parameter
  AND validation attributes on properties/ctor-params of the parameter's type (records, regular
  DTOs, IValidatableObject). Single source of truth for EOE034 firing.

- **EOE034 dual-reporting** from the generator pipeline. Previously the analyzer was the only
  reporter, which meant `dotnet build` output never surfaced the warning and snapshot tests
  could not exercise it. The generator now emits EOE034 alongside the analyzer (Info severity,
  non-failing) so build logs, CI artifacts, and snapshot tests all see the same diagnostic.

- **`SnapshotIntegrityTests.EOE_Snapshots_Contain_Their_Own_Diagnostic_Id`** — regex-walks
  every `Snapshots/*.verified.txt` whose filename matches `EOE<NNN>_*` and asserts the file
  contains `Id: EOE<NNN>` in its Diagnostics block, or carries a negative-case marker
  (`_No_Diagnostic`, `_Is_Valid`, `_Do_Not_Report`, `_Allowed`). Prevents the silent-pass
  bug class going forward: any future `EOEXXX_*` snapshot that records `Diagnostics: []` (or
  the wrong ID) fails CI.

### Fixed

- **EOE012**: guard at `Classifiers.cs:229` now correctly rejects primitives.
  Previously `type is not INamedTypeSymbol` evaluated `false` for `int` (which IS an
  `INamedTypeSymbol`) so `[AsParameters] int page` slipped through silently. Tightened
  to also reject `SpecialType != None` and `TypeKind.Enum`.

- **EOE016**: `ClassifyAsParameters` now scans the property bag of the outer type, not just
  constructor parameters. `[AsParameters]` on a property of an outer `[AsParameters]` type
  is now correctly flagged.

- **EOE023**: misleading test fixture renamed to
  `EOE023_Error_Custom_Is_Known_Factory_No_Diagnostic`. `Error.Custom(code, ...)` is a
  first-class recognized factory at `ErrorInference.cs:147`; the EOE023 path is reached
  only via user-defined `Error` shadowing types through the semantic fallback at
  `ErrorInference.cs:248-253`.

## [3.6.7] - 2026-04-21

### Internal

- **EPS05 follow-on**: propagated `in`-modifier to remaining readonly-struct call sites missed in v3.6.6 —
  intra-analyzer dispatch (`AnalyzeEndpoint`, `ValidateConstraintTypes`, `CheckForValidationAttributes`,
  `ValidateSingleRouteConstraint`, `ValidateCatchAllConstraint`, `ValidateTypedConstraint`),
  `ApiVersioningValidator.Validate` (passes `versioning` by `in` to its two sub-validators, and is itself
  now called with `in versioning` from the generator), and `ResultsUnionTypeBuilder.BuildFallbackResult`
  (takes `middleware` by `in`).

## [3.6.6] - 2026-04-21

### Fixed

- **ErrorOrContext incremental caching**: rewrote as a value-equatable bundle of support-flag booleans; all symbol
  matching now uses pure metadata-name comparison with no live `Compilation` or `ISymbol` retention. The previous
  implementation compared `_compilation` by `ReferenceEquals`, causing the incremental pipeline to invalidate the
  `ErrorOrContext` step on every compilation refresh and making `Generator_Caches_Output_When_Source_Unchanged` fail.

- **Analyzer early-return scoping**: custom HTTP methods (e.g., `[ErrorOrEndpoint("CONNECT", "/path/{id}")]`) with
  route parameters silently skipped EOE006, EOE008, EOE009, and EOE039 diagnostics. The `return` when
  `ParseMethodString` returned null exited the entire `AnalyzeEndpoint` method instead of just the route-binding block.

- **HttpVerb doc comment**: corrected misleading "No default/discard arms" comment — the enum's switch expressions do
  have defensive discard arms (`_ => throw`), which is intentional for the `byte`-backed enum.

### Changed

- **Dependencies**:
    - `ANcpLua.NET.Sdk` 2.22.1 → 3.0.1 (major — aligned with ecosystem-wide SDK v3 migration)
    - `ANcpLua.Analyzers` 1.19.4 → 1.26.1
    - `ANcpLua.Roslyn.Utilities` → 1.56.1 (AwaitableContext migration)
    - .NET SDK 10.0.103 → 10.0.202, plus dependabot bumps for Meziantou, Verify, SourceLink, aspnetcore group.

- **Renamed `EmitJsonConfigExtension`** to `EmitAddErrorOrEndpointsExtension` — the method emits the
  `AddErrorOrEndpoints()` service registration extension, not JSON configuration.

- **Typed `IsBodyless` in analyzer**: EOE008 and EOE009 now use `HttpVerb.IsBodyless()` with string fallback for custom
  verbs, replacing the previous string-only `WellKnownTypes.HttpMethod.IsBodyless()` calls.

### Internal

- `SymbolAnalysisContext` parameters take `in` throughout `ErrorOrEndpointAnalyzer` (EPS05 — 80-byte readonly struct).
- `ErrorOrContext` matching methods (`MatchesType`, `IsOrImplements`, `IsOrInheritsFrom`, `RequiresValidation`, etc.)
  are now static (CA1822); ~40 call sites migrated to `ErrorOrContext.X(...)`.
- Dead parameters removed from `BuildParameterMetas`, `CreateParameterMeta`, `ClassifyFromRouteParameter`.
- `EmitValidationDictBuilder` rewritten from interpolated strings to chained `Append`/`AppendLine` (MA0028).
- Misc analyzer-fix cleanup: brace-wrapping, named parameters on ambiguous positional args, char overloads for
  `IndexOf`/`Contains`, zero-alloc `StringBuilder.Append(string, int, int)`, explicit `StringComparison.Ordinal`.

## [3.6.0] - 2026-02-13

### Added

- **HttpVerb enum**: Replaced string-based HTTP method comparisons throughout the core generator pipeline with a
  strongly-typed `HttpVerb` enum, providing compile-time exhaustiveness checks and eliminating string comparison bugs.

- **EmitContext record struct**: Flattened deeply nested Roslyn pipeline tuples into a named `EmitContext` record
  struct,
  improving readability of `RegisterSourceOutput` callbacks.

- **MapCallEmitter**: Extracted shared map call emission helpers (`EmitMapCallStart`/`EmitMapCallEnd`) used by both
  grouped and ungrouped endpoint emission, eliminating code duplication.

- **ValidationResolverEmitter**: New emitter for validation resolver support with DataAnnotations integration.

- **Validation showcase sample**: Added `ErrorOrX.Validation.Showcase` sample project demonstrating validation patterns.

### Changed

- **Generic CombineAll**: Replaced hand-written `CombineSix`/`CombineNine` provider combiners with a generic
  `CombineAll<T>(params IncrementalValuesProvider<T>[])` using pairwise loop (163 lines → 47 lines).

- **Per-concern middleware emission**: Split monolithic `EmitMiddlewareCalls` into 4 focused per-concern methods
  (`EmitAuthorizationMiddleware`, `EmitRateLimitingMiddleware`, `EmitOutputCacheMiddleware`, `EmitCorsMiddleware`).

- **Pure `CollectSerializableTypes`**: Extracted serializable type collection as a pure method from the analyzer.

- **Exhaustive switch expressions**: Added `ArgumentOutOfRangeException` discard arms to all `ParameterSource` and
  `HttpVerb` switch expressions for compile-time safety.

- **`in` parameter optimization**: Added `in` modifier to 5 `MiddlewareInfo` and `VersioningInfo` readonly record struct
  parameters to avoid unnecessary copies.

- **Updated dependencies**: ANcpLua.Roslyn.Utilities 1.31.0 → 1.33.0.

## [3.5.0] - 2026-02-08

### Changed

- **Emitter cohesion refactoring**: Improved expressiveness and removed incoherent patterns in
  `ErrorOrEndpointGenerator.Emitter.cs`:
    - Removed passthrough wrappers (`EmitParameterBinding`, `BuildArgumentExpression`) that added indirection without
      logic — callers now use `BindingCodeEmitter` directly
    - Unified `WrapReturn` — eliminated duplicate local function in `EmitUnionTypeErrorHandling` by threading
      `InvokerContext` through `EmitValidationHandling` and `EmitErrorTypeSwitch`, also removing `Func<string, string>`
      delegate allocations
    - Collapsed `GetSuccessFactoryWithLocation` from 4 sequential guard clauses into a single positive condition
    - Simplified `HasValidatableTypes` from manual nested loop to `Any()`/`Any()` LINQ expression
    - Simplified `SortEndpoints` from manual array copy + `Array.Sort` to idiomatic `OrderBy`/`ThenBy` chain

- **Nullable suppression fix**: Replaced `constant.Value.ToString()!` in `ErrorOrContext.TypedConstantToLiteral` with
  `Convert.ToString(constant.Value, CultureInfo.InvariantCulture) ?? "null"` — removes hidden nullable assumption and
  uses `InvariantCulture` consistently with adjacent numeric arms.

## [3.4.0] - 2026-02-07

### Changed

- **Test suite cleanup**: Removed redundant assertion-based tests (-7,823 lines), consolidated shared boilerplate into
  dedicated snapshot tests. 446 tests remain with identical coverage.

- **Updated dependencies**: ANcpLua.Roslyn.Utilities 1.28.0 → 1.30.2, cleaned up .editorconfig with generator-specific
  suppression rationale.

- **Generator code cleanup**: Removed unused `ParameterSource` properties, simplified constructor signatures, added
  documentation comments for suppressed warnings in .csproj.

### Fixed

- **Integration tests missing from solution**: Added `ErrorOrX.Integration.Tests` to `ErrorOrX.slnx`.

- **Documentation accuracy**: Fixed README analyzer count (38 → 41), corrected CLAUDE.md dependency versions.

## [3.3.0] - 2026-02-04

### Removed

- **tools/ directory**: Removed internal DiagnosticsAlignment tooling
    - `DiagnosticsAlignment.Analyzers` was orphaned (not referenced by any project)
    - `DiagnosticsAlignment.Host` was dead code (empty class with unused AdditionalFiles)
    - `DiagnosticsAlignment.Tool` functionality moved to ANcpLua.Analyzers

### Fixed

- **MSB4011 double-import warning**: Added `DirectoryBuildPropsImported` guard property to prevent nested
  `Directory.Build.props` from importing root twice

- **AL0018 false positive**: Moved suppression to root `Directory.Build.props` since repo uses CPM
  (`ManagePackageVersionsCentrally=true`) which AL0018 couldn't detect without AdditionalFiles

- **Unused properties in ParameterSource**: Removed `IsFromRequest`, `RequiresJsonContext`, `IsSpecialType`,
  `IsComposite` properties that were never read. Constructor params kept as discards for API stability.

## [3.2.0] - 2026-02-01

### Fixed

- **BUG-001: TryGetReferencedSymbol NRE for ILocalSymbol**: Fixed `NullReferenceException` when error type inference
  encountered local variables referencing Error factories. `ILocalSymbol` has no `ContainingAssembly`, but is always
  in scope for the current method.

- **BUG-002: AttributeClass null checks**: Added null guards on `attr.AttributeClass` in `HasParameterAttribute` and
  `TryGetAttributeName` methods. `AttributeClass` can be null for malformed attributes or missing references.

- **BUG-004: BuildRouteParameterLookup determinism**: Changed from "last wins" to "first wins" semantics when multiple
  parameters bind to the same route name. This provides deterministic behavior and prevents silent data loss.

- **BUG-005: GroupAggregator empty endpoints**: Added defensive check before accessing first element of `endpoints`
  array in `CreateAggregate`. Prevents undefined behavior if collection is empty.

- **N+1 symbol lookup performance**: Fixed N+1 performance issue where `ErrorOrContext` was created once per endpoint,
  causing 90+ symbol lookups per endpoint. Now creates `ErrorOrContext` once per compilation using
  `CompilationProvider` with `.Combine()` pattern. Reduces symbol lookups from N×90 to 90 for N endpoints.

### Added

- **BugRegressionTests**: New test class with regression tests for BUG-001 through BUG-005 to prevent future
  regressions.

- **DiagnosticTests**: Comprehensive test class covering 26 diagnostic scenarios including EOE003 (route parameter not
  bound),
  EOE005 (invalid route pattern), EOE006 (multiple body sources), EOE011-EOE016 (invalid binding types), EOE017-EOE021
  (type restrictions), EOE023 (constraint mismatch), EOE025 (ambiguous binding), and EOE032 (unknown error factory).
  Increases diagnostic test coverage from 6/32 to 32/32.

## [3.0.1] - 2026-01-25

### Fixed

- **Package installation issue**: Removed `developmentDependency=true` from `.nuspec` to prevent NuGet from
  automatically adding `PrivateAssets=all` when installing via `dotnet add package`. Added MSBuild target in `.props`
  that explicitly adds ErrorOrX reference with `PrivateAssets=none` if not already present. Users no longer need to
  manually edit `.csproj` after installation.

## [3.0.0] - 2026-01-25

### Changed

- **Consolidated type unwrapping logic**: Moved duplicate `UnwrapNullableType` implementations from `RouteValidator` and
  `ErrorOrEndpointAnalyzer` into `TypeNameHelper.UnwrapNullable`. Reduces code duplication and ensures consistent
  nullable type handling across the generator.

- **Consolidated route parameter lookup**: Unified `BuildMethodParamsByRouteName` and `BuildRouteMethodParameterLookup`
  into `RouteValidator.BuildRouteParameterLookup` with optional `requireTypeFqn` parameter. Eliminates duplicate
  dictionary-building logic between generator and analyzer.

- **Decomposed EmitInvoker method**: Refactored 95-line `EmitInvoker` into focused single-responsibility methods:
  `ComputeInvokerContext`, `EmitBodyCode`, `EmitErrorHandling`, `EmitWrapperMethod`, `EmitCoreMethod`. Introduced
  `InvokerContext` record struct with clear flag separation (`HasFormBinding`, `HasBodyBinding`, `NeedsAwait`).
  Generated code is byte-identical to previous version.

- **Removed Match API dependency from generated code**: The fallback error handling path now uses the minimal
  `ErrorOr<T>` interface (`IsError`/`Errors`/`Value`) instead of the convenience `Match` API. This reduces the
  runtime coupling between generated endpoints and the ErrorOr library, making the generated code more portable
  and easier to understand. Removed the unused `GetMatchFactoryWithLocation` helper and `MatchFactory` property
  from `SuccessResponseInfo`.

### Fixed

- **Test analyzer cleanups**: Sealed test helper records, added a shared `Unreachable` helper, and adjusted interface
  tests to satisfy CA1820, CA1812, CA1826, and CA2201.

### Documentation

- **Enterprise guidance**: Documented upstreaming `Throw.UnreachableException` changes to ANcpLua.NET.Sdk and bumping
  `global.json` `msbuild-sdks` to the new SDK version (plus `Directory.Packages.props` if a package reference is added).

## [2.6.3] - 2026-01-18

### Removed

- **AotJsonGenerator and related attributes**: Removed the `[AotJson]` and `[AotJsonAssembly]` attributes along with
  the `AotJsonGenerator`. These features attempted to auto-generate `[JsonSerializable]` attributes, but due to a
  fundamental source generator limitation (generators run in parallel and cannot add attributes that other generators
  will see), the STJ generator never processed these generated attributes. Users must manually add `[JsonSerializable]`
  attributes to their `JsonSerializerContext`.

- **AOTJ diagnostics**: Removed AOTJ001-AOTJ005 diagnostics since the AotJson feature has been removed.

## [2.6.2] - 2026-01-18

### Fixed

- **False positive EOE007 warnings for generic types**: Fixed type matching to correctly compare types like
  `List<Todo>` against the generator's fully-qualified `List<global::Todo>`. The `TypeNameHelper.Normalize`
  method now strips all `global::` prefixes including those inside generic type arguments.

## [2.6.1] - 2026-01-18

Re-release with correct generated code. The 2.6.0 package was inadvertently built from stale code.

## [2.6.0] - 2026-01-17

### Added

- **Fluent Configuration Builder**: New `AddErrorOrEndpoints()` extension method with fluent API for configuring JSON
  options:

```csharp
services.AddErrorOrEndpoints(options => options
    .UseJsonContext<AppJsonSerializerContext>()  // Register AOT-compatible JSON context
    .WithCamelCase()                              // Enable camelCase naming (default: true)
    .WithIgnoreNulls());                          // Ignore null values (default: true)
```

### Removed

- `AddErrorOrEndpointJson<TContext>()` - replaced by `AddErrorOrEndpoints()` fluent builder.
- `ErrorOrLegacyParameterBinding` MSBuild property - smart parameter binding is now always enabled.

### Fixed

- **Native AOT Runtime Support**: Fixed critical runtime failure where AOT-published apps would throw
  `NotSupportedException: JsonTypeInfo metadata for type 'Task<Results<...>>' was not provided`.

### Changed

#### Handler Pattern for AOT Compatibility

The generated endpoint handlers now use a wrapper pattern that properly writes responses to `HttpContext`:

```csharp
// Before: Returned Task<Results<...>> which failed in AOT
private static async Task<Results<Ok<Todo>, NotFound<ProblemDetails>>> Invoke_Ep0(HttpContext ctx)
{
    // ... logic returning Results<...>
}

// After: Returns Task (matches RequestDelegate) and calls ExecuteAsync
private static async Task Invoke_Ep0(HttpContext ctx)
{
    var __result = await Invoke_Ep0_Core(ctx);
    await __result.ExecuteAsync(ctx);  // Writes response to HttpContext
}

private static async Task<Results<...>> Invoke_Ep0_Core(HttpContext ctx)
{
    // ... logic returning Results<...>
}
```

#### Accepts Metadata via WithMetadata

Replaced `.Accepts<T>()` (which requires `RouteHandlerBuilder`) with `.WithMetadata(AcceptsMetadata)` (which works on
`IEndpointConventionBuilder`):

```csharp
// Before: Required Delegate cast for RouteHandlerBuilder
app.MapPost("/todos", (Delegate)Invoke_Ep0)
    .Accepts<CreateTodoRequest>("application/json")

// After: Uses AcceptsMetadata for broader compatibility
app.MapPost("/todos", Invoke_Ep0)
    .WithMetadata(new AcceptsMetadata(new[] { "application/json" }, typeof(CreateTodoRequest)))
```

### Technical Details

The root cause was that passing handlers with `(Delegate)` cast to `Map*` methods forced ASP.NET Core to use
reflection-based `RequestDelegateFactory`, which requires JSON metadata for `Task<Results<...>>` - metadata that doesn't
exist because these are BCL types.

The fix:

1. Handlers now return `Task` (matching `RequestDelegate` signature) instead of `Task<Results<...>>`
2. The wrapper calls `IResult.ExecuteAsync(HttpContext)` to write the response
3. Core logic remains in a `_Core` method that returns typed `Results<...>` for OpenAPI documentation
4. No `(Delegate)` cast needed - the handler naturally matches `RequestDelegate`

---

## [2.4.0] - 2026-01-13

### Added

- **New `Or*` extension methods** for fluent nullable-to-ErrorOr conversion:
    - `.OrNotFound(description)` - Returns NotFound error if null
    - `.OrValidation(description)` - Returns Validation error if null
    - `.OrUnauthorized(description)` - Returns Unauthorized error if null
    - `.OrForbidden(description)` - Returns Forbidden error if null
    - `.OrConflict(description)` - Returns Conflict error if null
    - `.OrFailure(description)` - Returns Failure error if null

  Error codes are auto-generated from the type name (e.g., `Todo.NotFound`).

  ```csharp
  // Before (verbose)
  return _todos.Find(t => t.Id == id) is { } todo
      ? todo
      : Error.NotFound("Todo.NotFound", $"Todo {id} not found");

  // After (clean one-liner)
  return _todos.Find(t => t.Id == id).OrNotFound($"Todo {id} not found");
  ```

- **`ToErrorOr` overload for nullable types** with explicit error parameter

---

## [2.3.1] - 2026-01-13

### Documentation

- Streamlined README for NuGet package
- Added `docs/` folder with detailed documentation

---

## [2.3.0] - 2026-01-13

### Breaking Changes

#### Smart Parameter Binding Inference

The generator now infers parameter binding based on HTTP method and type:

```csharp
// POST/PUT/PATCH with complex type → automatically bound from body
[Post("/todos")]
public static ErrorOr<Todo> Create(CreateTodoRequest req)  // No [FromBody] needed!

// Interface types → automatically resolved from DI
[Get("/todos")]
public static ErrorOr<List<Todo>> GetAll(ITodoService svc)  // No [FromServices] needed!
```

**Breaking:** GET/DELETE with complex types now require explicit binding:

```csharp
// Before v2.3.0: Would silently try DI injection
// After v2.3.0: Error EOE025

[Get("/users")]
public static ErrorOr<List<User>> Search(SearchFilter filter)  // ❌ EOE025

// Fix with explicit attribute:
[Get("/users")]
public static ErrorOr<List<User>> Search([FromQuery] SearchFilter filter)  // ✅
// Or use [AsParameters] for expanded binding
```

### Added

- **EOE025 Diagnostic**: Error when GET/DELETE endpoints have complex type parameters without explicit binding attribute
- **Service Type Detection**: Interface types and common DI patterns (`*Repository`, `*Handler`, `*Manager`,
  `*Provider`, `*Factory`, `*Client`) are automatically detected as services
- **Complex Type Detection**: DTOs and request objects are distinguished from primitives and services

### Fixed

- **Incremental Caching**: Generator now properly caches outputs when source is unchanged. Fixed by removing
  `CompilationProvider` usage that cached `CSharpCompilation` references.

### Internal Changes

- Replaced dynamic max arity detection with hardcoded `const int maxArity = 6` to avoid `CompilationProvider`
- `ErrorOrContext` is now created lazily from `SemanticModel.Compilation` instead of early combination
- Added `GeneratorCachingTests` to verify incremental caching behavior
- Added XML documentation to core generator types

### Documentation

- Streamlined README to focus on quick start
- Created `docs/` folder with detailed documentation:
    - `docs/api.md` - Full API reference
    - `docs/parameter-binding.md` - Parameter binding details
    - `docs/diagnostics.md` - Analyzer warnings and errors

---

## [2.2.0] - 2026-01-12

### Breaking Changes

#### Split Package Architecture

The single `ErrorOrX` package has been split into two packages for cleaner separation:

```diff
- <PackageReference Include="ErrorOrX" Version="2.1.1" />
+ <PackageReference Include="ErrorOrX.Generators" Version="2.2.0" />
```

**Note:** `ErrorOrX.Generators` automatically brings in `ErrorOrX` as a dependency - you only need to reference the
generators package.

| Package               | Target           | Contents                                                                 |
|-----------------------|------------------|--------------------------------------------------------------------------|
| `ErrorOrX`            | `net10.0`        | Runtime types: `ErrorOr<T>`, `Error`, `ErrorType`, fluent API extensions |
| `ErrorOrX.Generators` | `netstandard2.0` | Source generator for ASP.NET Core Minimal API endpoints                  |

### Why Split?

- **Cleaner NuGet package structure**: Runtime DLL in `lib/net10.0/`, generator in `analyzers/dotnet/cs/`
- **Proper dependency flow**: Consumers get runtime types transitively via generator package dependency
- **Better tooling support**: IDE analyzers load from standard locations

### Migration

Update your package reference:

```xml
<!-- Before -->
<PackageReference Include="ErrorOrX" Version="2.1.1"/>

    <!-- After -->
<PackageReference Include="ErrorOrX.Generators" Version="2.2.0"/>
```

No code changes required - all namespaces remain `ErrorOr`.

### Internal Changes

- Consolidated test projects: `ErrorOr.Core.Tests` + `ErrorOr.Endpoints.Tests` → `ErrorOrX.Tests` +
  `ErrorOrX.Generators.Tests`
- Renamed sample project: `ErrorOr.Endpoints.Sample` → `ErrorOrX.Sample`
- Test count increased from 218 to 267 (merged comprehensive tests from both projects)
- Updated solution file to use new project structure

---

## [2.1.1] - 2026-01-12

### Changed

#### Generator Folder Restructure

Organized 17 generator files into logical subdirectories:

```
Generators/
├── Core/           (5 files) - Main generator partials
├── Models/         (3 files) - Data structures
├── TypeResolution/ (3 files) - Symbol/type computation
├── Validation/     (2 files) - Route validation
├── Helpers/        (3 files) - Utilities
└── OpenApiTransformerGenerator.cs
```

#### Generator Codebase Consolidation

Reduced generator file count from 21 to 17 files through strategic consolidation:

| Deleted File          | Merged Into         | Rationale                                  |
|-----------------------|---------------------|--------------------------------------------|
| `ErrorTypeNames.cs`   | `ErrorMapping.cs`   | SSOT: all error-to-HTTP logic in one place |
| `StatusCodeTitles.cs` | `ErrorMapping.cs`   | Only consumer was ErrorMapping             |
| `ParameterModels.cs`  | `EndpointModels.cs` | Both are endpoint-related data structures  |
| `AspNetContext.cs`    | *(deleted)*         | Dead code - duplicated ErrorOrContext      |

#### ErrorMapping.cs Now Single Source of Truth

```csharp
// Before: scattered across 3 files
ErrorTypeNames.Validation     // ErrorTypeNames.cs
StatusCodeTitles.Get(400)     // StatusCodeTitles.cs
ErrorMapping.Get(errorType)   // ErrorMapping.cs

// After: consolidated in ErrorMapping.cs
ErrorMapping.Validation           // Error type constants
ErrorMapping.GetStatusTitle(400)  // RFC 9110 titles
ErrorMapping.Get(errorType)       // HTTP mappings
ErrorMapping.IsKnownErrorType(s)  // Validation
ErrorMapping.AllErrorTypes        // Deterministic iteration
```

### Internal Changes

- Added `#region` sections to `ErrorMapping.cs` for logical separation
- Added `#region` sections to `EndpointModels.cs` for parameter/endpoint models
- Updated all references from `ErrorTypeNames.X` to `ErrorMapping.X`
- Updated `StatusCodeTitles.Get()` to `ErrorMapping.GetStatusTitle()`
- Renamed `ErrorTypeNamesSyncTests.cs` to `ErrorMappingSyncTests.cs`
- Removed unused `AspNetContext.cs` (all properties already in `ErrorOrContext.cs`)

### Tests

- All 49 tests passing
- Sync tests updated to validate `ErrorMapping` constants against runtime `ErrorType` enum

---

## [2.1.0] - 2026-01-10

### Added

- **BCL Middleware Attribute Detection**: Generator now recognizes and emits fluent calls for standard ASP.NET Core
  middleware attributes:

  | Attribute                         | Emitted Call                                            |
        |-----------------------------------|---------------------------------------------------------|
  | `[Authorize]`                     | `.RequireAuthorization()`                               |
  | `[Authorize("Policy")]`           | `.RequireAuthorization("Policy")`                       |
  | `[AllowAnonymous]`                | `.AllowAnonymous()`                                     |
  | `[EnableRateLimiting("policy")]`  | `.RequireRateLimiting("policy")`                        |
  | `[DisableRateLimiting]`           | `.DisableRateLimiting()`                                |
  | `[OutputCache]`                   | `.CacheOutput()`                                        |
  | `[OutputCache(Duration = 60)]`    | `.CacheOutput(p => p.Expire(TimeSpan.FromSeconds(60)))` |
  | `[OutputCache(PolicyName = "x")]` | `.CacheOutput("x")`                                     |
  | `[EnableCors("policy")]`          | `.RequireCors("policy")`                                |
  | `[DisableCors]`                   | `.DisableCors()`                                        |

- **Automatic Results<> Union Updates**: When middleware attributes are detected, the union type automatically includes
  appropriate HTTP result types:
    - `[Authorize]` adds `UnauthorizedHttpResult` (401) and `ForbidHttpResult` (403)
    - `[EnableRateLimiting]` adds `StatusCodeHttpResult` (429)

### Example

```csharp
// Before v2.1
app.MapMethods(@"/todos", new[] { "POST" }, (Delegate)Invoke_Ep3)
    .WithName("TodoApi_Create")
    .Accepts<CreateTodoRequest>("application/json");

// After v2.1 with [Authorize("Admin")] and [EnableRateLimiting("fixed")]
app.MapMethods(@"/todos", new[] { "POST" }, (Delegate)Invoke_Ep3)
    .WithName("TodoApi_Create")
    .Accepts<CreateTodoRequest>("application/json")
    .RequireAuthorization("Admin")      // NEW
    .RequireRateLimiting("fixed");      // NEW
```

### Internal Changes

- Added `MiddlewareInfo` record to track detected middleware configuration
- Added `ExtractMiddlewareAttributes()` to detect BCL attributes on endpoints
- Added `EmitMiddlewareCalls()` to emit corresponding fluent method calls
- Updated `ResultsUnionTypeBuilder` to include 401/403/429 in union when relevant
- Fallback to `IResult` when union exceeds 8 type parameters still works correctly

---

## [2.0.0] - 2026-01-10

### Breaking Changes

#### Single Package Architecture

Replaced two packages with one unified package:

```diff
- <PackageReference Include="ErrorOr.Core" Version="1.x" />
- <PackageReference Include="ErrorOr.Endpoints" Version="1.x" />
+ <PackageReference Include="ErrorOr" Version="2.0.0" />
```

#### Namespace Simplification

| Before (v1.x)                                                                                                      | After (v2.0.0)         |
|--------------------------------------------------------------------------------------------------------------------|------------------------|
| `using ErrorOr;`<br>`using ErrorOr.Core.ErrorOr;`<br>`using ErrorOr.Core.Errors;`<br>`using ErrorOr.Core.Results;` | `using ErrorOr;`       |
| `ErrorOr.Core.ErrorOr.ErrorOr<T>`                                                                                  | `ErrorOr.ErrorOr<T>`   |
| `ErrorOr.Core.Errors.Error`                                                                                        | `ErrorOr.Error`        |
| `ErrorOr.Endpoints.GetAttribute`                                                                                   | `ErrorOr.GetAttribute` |

#### Parameter Binding Attributes Now Optional

`[FromRoute]`, `[FromBody]`, `[FromQuery]` attributes are now automatically inferred:

```csharp
// Before (v1.x)
[Get("/todos/{id:int}")]
public static ErrorOr<Todo> GetById([FromRoute] int id) => ...

[Post("/todos")]
public static ErrorOr<Todo> Create([FromBody] CreateTodoRequest request) => ...

// After (v2.0.0) - attributes optional, inferred automatically
[Get("/todos/{id:int}")]
public static ErrorOr<Todo> GetById(int id) => ...

[Post("/todos")]
public static ErrorOr<Todo> Create(CreateTodoRequest request) => ...
```

### Added

#### Automatic AOT JSON Context Generation

No longer requires manual `JsonSerializerContext` definition. The generator automatically creates `ErrorOrJsonContext`
with all endpoint types:

```csharp
// Before (v1.x) - Manual context required
builder.Services.AddErrorOrEndpointJson<AppJsonSerializerContext>().AddOpenApi();

[JsonSerializable(typeof(Todo))]
[JsonSerializable(typeof(List<Todo>))]
internal partial class AppJsonSerializerContext : JsonSerializerContext;

// After (v2.0.0) - Automatic, zero config
builder.Services.AddOpenApi();
// ErrorOrJsonContext is auto-generated with all types
```

#### Automatic Location Header for POST Endpoints

POST endpoints returning 201 Created now automatically include Location header when the response type has an `Id`
property:

```csharp
[Post("/todos")]
public static ErrorOr<Todo> Create(CreateTodoRequest req)
{
    var todo = new Todo(nextId++, req.Title);
    return todo;
}
// Returns: 201 Created
// Location: /todos/{Id}  <- Automatic!
```

#### Added `IsSuccess` Property

```csharp
ErrorOr<int> result = 42;
if (result.IsSuccess)  // NEW - inverse of IsError
{
    Console.WriteLine(result.Value);
}
```

#### Added `ToString()` Override

```csharp
ErrorOr<int> success = 42;
Console.WriteLine(success);  // "ErrorOr { IsError = False, Value = 42 }"

ErrorOr<int> error = Error.NotFound("Not.Found", "Item not found");
Console.WriteLine(error);  // "ErrorOr { IsError = True, FirstError = Not.Found }"
```

### Changed

- **Target Framework**: Now multi-targets `net10.0` (runtime) and `netstandard2.0` (generator)
- **Package Structure**: Single package contains both runtime DLL and analyzer/generator
- **JSON Serialization**: Automatic context generation replaces opt-in approach

### Removed

- `ErrorOr.Core` package (merged into `ErrorOr`)
- `ErrorOr.Endpoints` package (merged into `ErrorOr`)
- Manual `AddErrorOrEndpointJson<T>()` requirement
- Requirement for explicit `[FromRoute]`/`[FromBody]` attributes .

---

## [1.10.0] - 2024-02-14

### Added

- `ErrorType.Forbidden`
- README to NuGet package

## [1.9.0] - 2024-01-06

### Added

- `ToErrorOr`

## [1.0.0] - 2024-03-26

### Added

- `FailIf`

```csharp
public ErrorOr<TValue> FailIf(Func<TValue, bool> onValue, Error error)
```

```csharp
ErrorOr<int> errorOr = 1;
errorOr.FailIf(x => x > 0, Error.Failure());
```

### Breaking Changes

- `Then` that receives an action is now called `ThenDo`

```diff
-public ErrorOr<TValue> Then(Action<TValue> action)
+public ErrorOr<TValue> ThenDo(Action<TValue> action)
```

```diff
-public static async Task<ErrorOr<TValue>> Then<TValue>(this Task<ErrorOr<TValue>> errorOr, Action<TValue> action)
+public static async Task<ErrorOr<TValue>> ThenDo<TValue>(this Task<ErrorOr<TValue>> errorOr, Action<TValue> action)
```

- `ThenAsync` that receives an action is now called `ThenDoAsync`

```diff
-public async Task<ErrorOr<TValue>> ThenAsync(Func<TValue, Task> action)
+public async Task<ErrorOr<TValue>> ThenDoAsync(Func<TValue, Task> action)
```

```diff
-public static async Task<ErrorOr<TValue>> ThenAsync<TValue>(this Task<ErrorOr<TValue>> errorOr, Func<TValue, Task> action)
+public static async Task<ErrorOr<TValue>> ThenDoAsync<TValue>(this Task<ErrorOr<TValue>> errorOr, Func<TValue, Task> action)
```
