using ANcpLua.Roslyn.Utilities.Testing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace ErrorOrX.Generators.Tests;

public sealed class AuditHardeningTests : GeneratorTestBase
{
    [Fact]
    public async Task Bodyless_Assembly_Still_Emits_AddErrorOrEndpoints_And_Compiles()
    {
        const string Source = """
                              using ErrorOr;

                              namespace HealthProbe;

                              public static class HealthApi
                              {
                                  [Get("/health")]
                                  public static ErrorOr<string> Ping() => "ok";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Compiles();
        result.File("ErrorOrEndpointMappings.cs", static content =>
            content.Should().Contain("public static IErrorOrEndpointsBuilder AddErrorOrEndpoints("));
    }

    [Fact]
    public async Task Foreign_CancellationToken_Is_Not_Treated_As_System_CancellationToken()
    {
        const string Source = """
                              using ErrorOr;

                              namespace CustomDomain
                              {
                                  public sealed class CancellationToken
                                  {
                                      public string Reason { get; set; } = "";
                                  }

                                  public static class OrderApi
                                  {
                                      [Post("/orders/cancel")]
                                      public static ErrorOr<string> Cancel(CancellationToken request) => request.Reason;
                                  }
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Compiles();
        result.File("ErrorOrEndpointMappings.cs", static content =>
            content.Should().Contain("ctx.Request.ReadFromJsonAsync<global::CustomDomain.CancellationToken>"));
    }

    [Fact]
    public async Task RouteGroup_Prefix_Stripping_Respects_Segment_Boundaries()
    {
        const string Source = """
                              using ErrorOr;

                              namespace TodoProbe;

                              [RouteGroup("/api/v1/todo", ApiName = "TodosApi")]
                              public static class TodoApi
                              {
                                  [Get("/api/v1/todos/{id}")]
                                  public static ErrorOr<string> GetById(int id) => $"{id}";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Compiles();
        result.File("ErrorOrEndpointMappings.cs", static content =>
        {
            content.Should().Contain("MapGet(@\"/api/v1/todos/{id}\"");
            content.Should().NotContain("/s/{id}");
        });
    }

    [Fact]
    public async Task DuplicateRoute_Distinguishes_Groups_Versions_And_Mixed_Literal_Segments()
    {
        const string Source = """
                              using Asp.Versioning;
                              using ErrorOr;

                              namespace MultiRouteProbe;

                              [RouteGroup("/api/v1")]
                              public static class GroupV1Api
                              {
                                  [Get("/items")]
                                  public static ErrorOr<string> ListV1() => "v1";
                              }

                              [RouteGroup("/api/v2")]
                              public static class GroupV2Api
                              {
                                  [Get("/items")]
                                  public static ErrorOr<string> ListV2() => "v2";
                              }

                              [ApiVersion("1.0")]
                              [ApiVersion("2.0")]
                              public static class VersionedApi
                              {
                                  [Get("/reports")]
                                  [MapToApiVersion("1.0")]
                                  public static ErrorOr<string> GetReportV1() => "r1";

                                  [Get("/reports")]
                                  [MapToApiVersion("2.0")]
                                  public static ErrorOr<string> GetReportV2() => "r2";
                              }

                              public static class MixedSegmentApi
                              {
                                  [Get("/files/prefix-{id}.json")]
                                  public static ErrorOr<string> GetJson(int id) => $"{id}";

                                  [Get("/files/other-{id}.xml")]
                                  public static ErrorOr<string> GetXml(int id) => $"{id}";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().NotContain(static d => d.Id == "EOE004");
        result.Compiles();
    }

    [Fact]
    public async Task DuplicateRoute_Reports_Collision_Between_Grouped_And_Ungrouped_Effective_Paths()
    {
        const string Source = """
                              using ErrorOr;

                              namespace CollisionProbe;

                              [RouteGroup("/api/v1")]
                              public static class GroupedApi
                              {
                                  [Get("/todos")]
                                  public static ErrorOr<string> GroupedList() => "a";
                              }

                              public static class UngroupedApi
                              {
                                  [Get("/api/v1/todos")]
                                  public static ErrorOr<string> UngroupedList() => "b";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().Contain(static d => d.Id == "EOE004");
    }

    [Fact]
    public async Task ApiVersion_Double_Preserves_Minor_Digit_Without_Float_Truncation()
    {
        const string Source = """
                              using Asp.Versioning;
                              using ErrorOr;

                              namespace VersionProbe;

                              [ApiVersion(1.2)]
                              public static class DoubleVersionApi
                              {
                                  [Get("/double-version")]
                                  public static ErrorOr<string> Get() => "ok";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Compiles();
        result.File("ErrorOrEndpointMappings.cs", static content =>
        {
            content.Should().Contain("ApiVersion(1, 2)");
            content.Should().NotContain("ApiVersion(1, 1)");
        });
    }

    [Fact]
    public async Task JsonSerializerDefaults_Web_And_Multiple_UserContexts_Satisfy_EOE025()
    {
        const string Source = """
                              using ErrorOr;
                              using Microsoft.AspNetCore.Http;
                              using Microsoft.AspNetCore.Mvc;
                              using System.Text.Json;
                              using System.Text.Json.Serialization;

                              namespace JsonProbe;

                              public record Todo(int Id, string Title);

                              [JsonSerializable(typeof(Todo))]
                              internal partial class FirstContext : JsonSerializerContext { }

                              [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
                              [JsonSerializable(typeof(Todo))]
                              [JsonSerializable(typeof(ProblemDetails))]
                              [JsonSerializable(typeof(HttpValidationProblemDetails))]
                              internal partial class WebDefaultsContext : JsonSerializerContext { }

                              public static class TodoApi
                              {
                                  [Get("/todos/{id}")]
                                  public static ErrorOr<Todo> GetById(int id) => new Todo(id, "ok");
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().NotContain(static d => d.Id == "EOE025");
        result.Diagnostics.Should().NotContain(static d => d.Id == "EOE036");
    }

    [Fact]
    public async Task ErrorOrGenerateJsonContext_False_Still_Reports_EOE025_And_EOE036()
    {
        const string Source = """
                              using ErrorOr;
                              using System.Text.Json.Serialization;

                              namespace DisabledGenProbe;

                              public record Todo(int Id, string Title);

                              [JsonSerializable(typeof(Todo))]
                              internal partial class UserJsonContext : JsonSerializerContext { }

                              public static class TodoApi
                              {
                                  [Get("/todos/{id}")]
                                  public static ErrorOr<Todo> GetById(int id) => new Todo(id, "ok");
                              }
                              """;

        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp15);
        var tree = CSharpSyntaxTree.ParseText(Source, parseOptions, cancellationToken: TestContext.Current.CancellationToken);

        var references = Basic.Reference.Assemblies.Net110.References.All
            .Cast<MetadataReference>()
            .Concat([
                MetadataReference.CreateFromFile(typeof(Microsoft.AspNetCore.Http.HttpContext).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(Microsoft.AspNetCore.Http.TypedResults).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(Microsoft.AspNetCore.Routing.IEndpointNameMetadata).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(Microsoft.Extensions.DependencyInjection.IServiceCollection).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(Error).Assembly.Location)
            ]);

        var probe = CSharpCompilation.Create("DisabledGenProbe", [tree], references);
        var compilation = probe.WithOptions(probe.Options
            .WithOutputKind(OutputKind.DynamicallyLinkedLibrary));

        var optionsProvider = new DictionaryOptionsProvider(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["build_property.ErrorOrGenerateJsonContext"] = "false"
        });

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new ErrorOrEndpointGenerator().AsSourceGenerator()],
            additionalTexts: [],
            parseOptions: parseOptions,
            optionsProvider: optionsProvider);

        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        var runResult = driver.GetRunResult();

        runResult.GeneratedTrees.Should().NotContain(static t => t.FilePath.EndsWith("ErrorOrJsonContext.g.cs", StringComparison.Ordinal));
        runResult.Diagnostics.Should().Contain(static d => d.Id == "EOE025");
        runResult.Diagnostics.Should().Contain(static d => d.Id == "EOE036");
    }

    [Fact]
    public async Task Foreign_Error_Type_Does_Not_Infer_ErrorOr_NotFound_Status()
    {
        const string Source = """
                              using ErrorOr;

                              namespace ForeignErrorProbe
                              {
                                  public static class Error
                                  {
                                      public static string NotFound() => "not-an-error-or";
                                  }

                                  public static class ItemApi
                                  {
                                      [Get("/items")]
                                      public static ErrorOr<string> Get()
                                      {
                                          var text = Error.NotFound();
                                          return text;
                                      }
                                  }
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Compiles();
        result.File("ErrorOrEndpointMappings.cs", static content =>
            content.Should().NotContain(".ProducesProblem(404)"));
    }

    private sealed class DictionaryOptionsProvider(IReadOnlyDictionary<string, string> globalOptions)
        : AnalyzerConfigOptionsProvider
    {
        private readonly DictionaryOptions _global = new(globalOptions);

        public override AnalyzerConfigOptions GlobalOptions => _global;
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => DictionaryOptions.Empty;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => DictionaryOptions.Empty;

        private sealed class DictionaryOptions(IReadOnlyDictionary<string, string> values) : AnalyzerConfigOptions
        {
            public static readonly DictionaryOptions Empty = new(new Dictionary<string, string>());

            public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value!);
        }
    }
}
