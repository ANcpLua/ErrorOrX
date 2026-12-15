# GitHub Workflows

CI/CD workflows for ErrorOrX.

## Workflows

| Workflow             | Trigger              | Purpose                                                            |
|----------------------|----------------------|-------------------------------------------------------------------|
| `nuget-publish.yml`  | Tag push (`v*`)      | Runs `warnings.yml` first, then pack + `dotnet nuget push --skip-duplicate` to NuGet (version from the tag) |
| `tests.yml`          | PR / push to `main`  | **Gate**: builds `ErrorOrX.slnx` in Release and runs its tests; the job `tests` is a required check of `main` |
| `warnings.yml`       | PR / push to `main`, called by `nuget-publish.yml` | **Gate**: `ref warnings --gate` builds `ErrorOrX.slnx` and runs Rider's inspections; fails on any warning or error of either (root `CLAUDE.md`, "Warnings") |
| `aot-publish.yml`    | PR / push to `main`  | **Gate**: Native AOT publish of a package-based sample; fails on any trim/AOT `ILxxxx` warning, then runs the binary and fails unless its requests return the expected codes |
| `version-check.yml`  | PR / push            | Audits version consistency                                        |
| `sdk-hardening.yml`  | 4x daily, PR touching project or SDK files | Audits `ANcpLua.NET.Sdk` adoption: fails when a project evaluates without the SDK (`AnalysisMode` other than `None`) or still names it as its project SDK, or on a banned package; warns when the `global.json` pin is behind nuget.org |

There is **no** `ci.yml` or `release.yml`. Publishing happens on tag push via `nuget-publish.yml`; a GitHub
release must still be created manually afterwards (`gh release create vX.Y.Z --generate-notes`).

## AOT gate (why it matters)

`aot-publish.yml` is the safety net for the AOT failure modes with no compile-time signal: a generated
endpoint slipping onto the reflection `RequestDelegateFactory` path, or generated validation emitting a
`[RequiresUnreferencedCode]` call site. A green `dotnet build` cannot catch these, so the workflow has two steps:

1. **Publish** with `dotnet publish -r linux-x64 -p:PublishAot=true`, grep the log and fail on any `ILxxxx`.
   Generated code carries no `[UnconditionalSuppressMessage]`, so a reflection path warns here.
2. **Run** the native binary and send it requests: `POST /api/todos` 200, `GET` of the new todo 200, `GET` of an
   unknown id 404, `POST` with a broken JSON body 400, and `GET /openapi/v1.json` 200 listing the generated
   operations. A clean publish alone is not proof: ErrorOrX.Generators 6.0.0 published with 0 IL warnings because
   `MapErrorOrEndpoints` suppressed IL2026/IL3050, and every endpoint then failed at run time (measured 2026-12-07).

## Artifacts

| Package | Location |
|---------|----------|
| ErrorOrX | `lib/net11.0/ErrorOrX.dll` |
| ErrorOrX.Generators | `analyzers/dotnet/cs/ErrorOrX.Generators.dll` |
