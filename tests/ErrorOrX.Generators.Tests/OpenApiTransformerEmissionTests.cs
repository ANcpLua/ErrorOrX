using ANcpLua.Roslyn.Utilities.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace ErrorOrX.Generators.Tests;

/// <summary>
///     OpenApiTransformers.g.cs compiles only against the Microsoft.AspNetCore.OpenApi package, which the
///     ASP.NET Core shared framework does not contain. The generator emits it only when that package is referenced,
///     so a web project without the package still builds.
/// </summary>
public sealed class OpenApiTransformerEmissionTests
{
    private const string TransformersHintName = "OpenApiTransformers.g.cs";

    // OpenApiTransformerGenerator runs alone here, so the source declares the [Get] marker
    // that ErrorOrEndpointGenerator injects in a real build.
    private const string Source = """
                                  using ErrorOr;

                                  namespace ErrorOr
                                  {
                                      [System.AttributeUsage(System.AttributeTargets.Method)]
                                      public sealed class GetAttribute : System.Attribute
                                      {
                                          public GetAttribute(string pattern) => Pattern = pattern;
                                          public string Pattern { get; }
                                      }
                                  }

                                  namespace OpenApiProbe
                                  {
                                      public static class TodoApi
                                      {
                                          /// <summary>Gets a todo by id.</summary>
                                          [Get("/todos/{id}")]
                                          public static ErrorOr<string> GetById(int id) => "todo";
                                      }
                                  }
                                  """;

    private static readonly Type[] s_webWithoutOpenApi =
    [
        typeof(HttpContext),
        typeof(TypedResults),
        typeof(IEndpointNameMetadata),
        typeof(IServiceCollection),
        typeof(Error)
    ];

    private static readonly Type[] s_webWithOpenApi =
    [
        .. s_webWithoutOpenApi,
        typeof(OpenApiServiceCollectionExtensions),
        typeof(OpenApiDocument)
    ];

    [Fact]
    public async Task Emits_Transformers_When_OpenApi_Package_Is_Referenced()
    {
        using var scope = TestConfiguration.WithAdditionalReferences(s_webWithOpenApi);
        using var result = await Test<OpenApiTransformerGenerator>.Run(Source, TestContext.Current.CancellationToken);

        result.Produces(TransformersHintName).Compiles();
        result.File(TransformersHintName,
            static content => content.Should().Contain("public static IServiceCollection AddErrorOrOpenApi("));
    }

    [Fact]
    public async Task Emits_Nothing_When_OpenApi_Package_Is_Missing()
    {
        using var scope = TestConfiguration.WithAdditionalReferences(s_webWithoutOpenApi);
        using var result = await Test<OpenApiTransformerGenerator>.Run(Source, TestContext.Current.CancellationToken);

        result.Files.Should().NotContain(static f => f.HintName == TransformersHintName);
        result.Compiles();
    }

    [Fact]
    public async Task Extracts_Enum_Query_And_Optional_FromRoute_Parameters()
    {
        const string EnumAndOptionalRouteSource = """
                                                  using ErrorOr;
                                                  using Microsoft.AspNetCore.Mvc;

                                                  namespace ErrorOr
                                                  {
                                                      [System.AttributeUsage(System.AttributeTargets.Method)]
                                                      public sealed class GetAttribute : System.Attribute
                                                      {
                                                          public GetAttribute(string pattern) => Pattern = pattern;
                                                          public string Pattern { get; }
                                                      }
                                                  }

                                                  namespace OpenApiProbe
                                                  {
                                                      public enum SortOrder { Asc, Desc }

                                                      public static class TodoApi
                                                      {
                                                          [Get("/todos/{id:int?}")]
                                                          public static ErrorOr<string> List([FromRoute] int? id, SortOrder order = SortOrder.Asc)
                                                              => $"{id}:{order}";
                                                      }
                                                  }
                                                  """;

        using var scope = TestConfiguration.WithAdditionalReferences([.. s_webWithOpenApi, typeof(Microsoft.AspNetCore.Mvc.FromRouteAttribute)]);
        using var result = await Test<OpenApiTransformerGenerator>.Run(EnumAndOptionalRouteSource, TestContext.Current.CancellationToken);

        result.Produces(TransformersHintName).Compiles();
        result.File(TransformersHintName, static content =>
        {
            content.Should().Contain("(\"id\", ParameterLocation.Path, false, JsonSchemaType.Integer, \"int32\", false)");
            content.Should().Contain("(\"order\", ParameterLocation.Query, false, JsonSchemaType.String, null, false)");
        });
    }

    /// <summary>
    ///     The members of an <c>[AsParameters]</c> type are parameters of their own, as ASP.NET Core's minimal APIs
    ///     describe them: constructor parameters, then settable properties, each with its location, its schema and
    ///     whether it is required (a property's initializer is no default). A route value takes the template's name.
    /// </summary>
    [Fact]
    public async Task AsParameters_Members_Become_Parameters()
    {
        const string AsParametersSource = """
                                          #nullable enable
                                          using ErrorOr;
                                          using Microsoft.AspNetCore.Http;
                                          using Microsoft.AspNetCore.Mvc;

                                          namespace ErrorOr
                                          {
                                              [System.AttributeUsage(System.AttributeTargets.Method)]
                                              public sealed class GetAttribute : System.Attribute
                                              {
                                                  public GetAttribute(string pattern) => Pattern = pattern;
                                                  public string Pattern { get; }
                                              }
                                          }

                                          namespace OpenApiProbe
                                          {
                                              public enum SortOrder { Asc, Desc }

                                              public sealed record PaginationQuery(
                                                  int PageSize = 20,
                                                  string? Cursor = null,
                                                  [FromHeader(Name = "X-Tenant")] string Tenant = "default");

                                              public sealed class DocumentFilter
                                              {
                                                  public int FolderId { get; set; }
                                                  public int Limit { get; set; } = 10;
                                                  public string? Search { get; set; }
                                                  [FromQuery(Name = "sort_by")] public SortOrder SortBy { get; init; }
                                                  public int[]? Tags { get; set; }
                                                  public System.DateTime? Since { get; set; }
                                              }

                                              public static class DocumentApi
                                              {
                                                  [Get("/documents")]
                                                  public static ErrorOr<string> GetDocuments([AsParameters] PaginationQuery pagination)
                                                      => $"{pagination.PageSize}";

                                                  [Get("/folders/{folderId:int}/documents")]
                                                  public static ErrorOr<string> Search([AsParameters] DocumentFilter filter)
                                                      => $"{filter.FolderId}";
                                              }
                                          }
                                          """;

        await VerifyTransformersAsync(AsParametersSource);
    }

    /// <summary>
    ///     Form values and files are the fields of an object schema in the form request body: <c>IFormFile</c> is a
    ///     binary string, <c>IFormFileCollection</c> and <c>IReadOnlyList&lt;IFormFile&gt;</c> (both read from
    ///     <c>form.Files</c>) an array of them, a <c>[FromForm]</c> record contributes its constructor parameters, and a
    ///     field without a default that is not nullable is required. An endpoint without files also accepts
    ///     <c>application/x-www-form-urlencoded</c>.
    /// </summary>
    [Fact]
    public async Task Form_Values_And_Files_Become_The_Form_Request_Body()
    {
        const string FormSource = """
                                  #nullable enable
                                  using System.Collections.Generic;
                                  using ErrorOr;
                                  using Microsoft.AspNetCore.Http;
                                  using Microsoft.AspNetCore.Mvc;

                                  namespace ErrorOr
                                  {
                                      [System.AttributeUsage(System.AttributeTargets.Method)]
                                      public sealed class PostAttribute : System.Attribute
                                      {
                                          public PostAttribute(string pattern) => Pattern = pattern;
                                          public string Pattern { get; }
                                      }
                                  }

                                  namespace OpenApiProbe
                                  {
                                      public sealed record UploadForm(string Title, IFormFile Attachment, int? Pages = null);

                                      public static class UploadApi
                                      {
                                          [Post("/documents")]
                                          public static ErrorOr<string> Upload(IFormFile file) => file.FileName;

                                          [Post("/documents/batch")]
                                          public static ErrorOr<string> UploadMany(IFormFileCollection files) => $"{files.Count}";

                                          [Post("/documents/list")]
                                          public static ErrorOr<string> UploadList(IReadOnlyList<IFormFile> files) => $"{files.Count}";

                                          [Post("/documents/titled")]
                                          public static ErrorOr<string> UploadTitled(IFormFile? file, [FromForm] string title, [FromForm] int[] tags)
                                              => title;

                                          [Post("/documents/form")]
                                          public static ErrorOr<string> UploadWithForm([FromForm] UploadForm form) => form.Title;

                                          [Post("/notes")]
                                          public static ErrorOr<string> Note([FromForm] string text, [FromForm] int? priority) => text;
                                      }
                                  }
                                  """;

        await VerifyTransformersAsync(FormSource);
    }

    [Fact]
    public async Task Generic_And_Private_Or_FileLocal_Types_Compile_Cleanly()
    {
        const string EdgeCaseSource = """
                                      using ErrorOr;

                                      namespace ErrorOr
                                      {
                                          [System.AttributeUsage(System.AttributeTargets.Method)]
                                          public sealed class GetAttribute : System.Attribute
                                          {
                                              public GetAttribute(string pattern) => Pattern = pattern;
                                              public string Pattern { get; }
                                          }
                                      }

                                      namespace OpenApiProbe
                                      {
                                          /// <summary>A paged container.</summary>
                                          /// <typeparam name="T">The item type.</typeparam>
                                          public sealed record PagedResult<T>(T[] Items);

                                          /// <summary>File-scoped helper response.</summary>
                                          file sealed record FileLocalDto(string Value);

                                          public static class EdgeApi
                                          {
                                              /// <summary>Private nested helper.</summary>
                                              private sealed record PrivateNestedDto(string Secret);

                                              [Get("/paged")]
                                              public static ErrorOr<PagedResult<string>> GetPaged() => new PagedResult<string>([]);

                                              [Get("/private")]
                                              private static ErrorOr<PrivateNestedDto> GetPrivate() => new PrivateNestedDto("x");

                                              [Get("/file")]
                                              private static ErrorOr<FileLocalDto> GetFileLocal() => new FileLocalDto("y");
                                          }
                                      }
                                      """;

        using var scope = TestConfiguration.WithAdditionalReferences(s_webWithOpenApi);
        using var result = await Test<OpenApiTransformerGenerator>.Run(EdgeCaseSource, TestContext.Current.CancellationToken);

        result.Produces(TransformersHintName).Compiles();
        result.File(TransformersHintName, static content =>
        {
            content.Should().Contain("typeof(global::OpenApiProbe.PagedResult<>)");
            content.Should().NotContain("PrivateNestedDto");
            content.Should().NotContain("FileLocalDto");
        });
    }

    private static async Task VerifyTransformersAsync(string source)
    {
        using var scope = TestConfiguration.WithAdditionalReferences(
            [.. s_webWithOpenApi, typeof(Microsoft.AspNetCore.Mvc.FromFormAttribute), typeof(IFormFile)]);
        using var result = await Test<OpenApiTransformerGenerator>.Run(source, TestContext.Current.CancellationToken);

        await Snapshot.MatchAsync(GeneratorTestBase.Describe(result));
        result.Produces(TransformersHintName).Compiles();
    }
}
