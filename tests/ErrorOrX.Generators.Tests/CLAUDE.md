# ErrorOrX.Generators.Tests

Snapshot tests for the ErrorOrX source generator. Target: `net11.0`.

## Running Tests

```bash
dotnet test --project tests/ErrorOrX.Generators.Tests
dotnet test --project tests/ErrorOrX.Generators.Tests --filter-class "*ResultsUnionTypeBuilder*"
dotnet test --project tests/ErrorOrX.Generators.Tests --filter-method "*Payload_Returns_Ok200*"
```

## Test Categories

### Generator Output Tests

Snapshot tests verify generated code matches expected output:

| Test Area         | What It Tests                                  |
|-------------------|------------------------------------------------|
| Basic endpoints   | Simple GET/POST/PUT/DELETE handlers            |
| Parameter binding | Route, query, body, service inference          |
| Results union     | `Results<Ok<T>, NotFound<PD>, ...>` generation |
| Middleware        | Authorization, rate limiting, caching emission |
| JSON context      | `ErrorOrJsonContext` generation                |

### Analyzer Tests

Verify diagnostics are emitted correctly:

| Diagnostic | Test Coverage                                |
|------------|----------------------------------------------|
| EOE001     | Invalid return type                          |
| EOE002     | Handler must be static                       |
| EOE003-005 | Route validation                             |
| EOE021     | Ambiguous parameter binding                  |
| EOE034-036 | Validation reflection, JSON context warnings |
| EOE037     | `ErrorOr<T>.Value` read outside a pattern (`ErrorOrValueAccessAnalyzerTests`, against the real union) |

`FprogUnionRulesTests` runs the ANcpLua.Fprog.Analyzers DLL the build references over code that matches on
`ErrorOr<T>` and checks FP0404, FP0501, FP0502, FP0503 and the compiler's CS8509.

## Snapshot Testing

Generator output tests call `VerifyAsync(source)` or `VerifyWithoutVersioningAsync(source)` from `GeneratorTestBase`:

```csharp
[Fact]
public async Task Endpoint_With_Body_Generates_AcceptsMetadata()
{
    const string Source = """
        [Post("/todos")]
        public static ErrorOr<Todo> Create(CreateTodoRequest req) => ...
        """;

    await VerifyAsync(Source);
}
```

`Snapshot.MatchAsync` compares the text with `Snapshots/{TestClass}.{TestMethod}.verified.txt`: a `--- HintName`
line before each generated source (the shared attributes file is left out), then `--- Diagnostics` with one
`Id: …, Severity: …, Message: …` line per diagnostic. A missing or different file fails the test and writes
`.received.txt` beside it (git ignores it); review it and move it over the `.verified.txt` to approve.
`SnapshotIntegrityTests` checks that a snapshot named for an `EOE<NNN>` diagnostic contains `Id: EOE<NNN>`.
Verify.XunitV3 did this until 2026-12-14 (`CHANGELOG.md`, Unreleased).

## Test Infrastructure

| File                        | Purpose                                                                   |
|-----------------------------|---------------------------------------------------------------------------|
| `GeneratorTestBase.cs`      | Runs the generator with the reference set, snapshot text, compile check   |
| `GeneratorRunner.cs`        | Two-run incremental generator runner, caching and forbidden-type checks   |
| `TestReferences.cs`         | `.NET 11` runtime BCL metadata references with explicit opt-in packages   |
| `AnalyzerTestBase.cs`       | Runs Roslyn analyzers with `{|ID:span|}` inline diagnostic markup         |
| `Snapshot.cs`               | Approved-file comparison; the folder comes from the `SnapshotDirectory` assembly metadata in the project file |
| `SnapshotIntegrityTests.cs` | Snapshot names against their diagnostics                                  |

## Dependencies

| Package           | Purpose           |
|-------------------|-------------------|
| xunit.v3.mtp-v2   | xUnit v3 with MTP |
| AwesomeAssertions | Fluent assertions |
