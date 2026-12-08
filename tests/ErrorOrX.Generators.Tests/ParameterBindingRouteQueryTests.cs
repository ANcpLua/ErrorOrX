namespace ErrorOrX.Generators.Tests;

/// <summary>
///     Tests for implicit primitive binding (route by name match, query for unmapped primitives,
///     primitive collections), and custom binding via static TryParse on user-defined types.
/// </summary>
public class ParameterBindingRouteQueryTests : GeneratorTestBase
{
    [Fact]
    public async Task Type_With_TryParse_Uses_Custom_Binding()
    {
        const string Source = """
                              using ErrorOr;

                              public readonly struct CustomId
                              {
                                  public int Value { get; }
                                  private CustomId(int value) => Value = value;
                                  public static bool TryParse(string? s, out CustomId result)
                                  {
                                      if (int.TryParse(s, out var value))
                                      {
                                          result = new CustomId(value);
                                          return true;
                                      }
                                      result = default;
                                      return false;
                                  }
                              }

                              public static class Api
                              {
                                  [Get("/items/{id}")]
                                  public static ErrorOr<string> GetById(CustomId id) => $"Item {id.Value}";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("CustomId.TryParse");
    }

    [Fact]
    public async Task Route_Parameter_Name_Match_Binds_From_Route()
    {
        const string Source = """
                              using ErrorOr;

                              public static class Api
                              {
                                  [Get("/todos/{id}")]
                                  public static ErrorOr<string> GetById(int id) => $"Todo {id}";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("TryGetRouteValue(ctx, \"id\"");
    }

    [Fact]
    public async Task Multiple_Route_Parameters_Bind_Correctly()
    {
        const string Source = """
                              using ErrorOr;

                              public static class Api
                              {
                                  [Get("/users/{userId}/posts/{postId}")]
                                  public static ErrorOr<string> GetPost(int userId, int postId)
                                      => $"User {userId} Post {postId}";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("TryGetRouteValue(ctx, \"userId\"");
        generated.Should().Contain("TryGetRouteValue(ctx, \"postId\"");
    }

    [Fact]
    public async Task Guid_Route_Parameter_Uses_TryParse()
    {
        const string Source = """
                              using ErrorOr;
                              using System;

                              public static class Api
                              {
                                  [Get("/items/{id}")]
                                  public static ErrorOr<string> GetById(Guid id) => id.ToString();
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("Guid.TryParse");
    }

    [Fact]
    public async Task Primitive_NotInRoute_Infers_Query()
    {
        const string Source = """
                              using ErrorOr;

                              public static class Api
                              {
                                  [Get("/search")]
                                  public static ErrorOr<string> Search(string query, int page) => $"Query: {query}, Page: {page}";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("TryGetQueryValue(ctx, \"query\"");
        generated.Should().Contain("TryGetQueryValue(ctx, \"page\"");
    }

    [Fact]
    public async Task Primitive_Array_Binds_As_Query_Collection()
    {
        const string Source = """
                              using ErrorOr;

                              public static class Api
                              {
                                  [Get("/filter")]
                                  public static ErrorOr<string> Filter(int[] ids) => $"Count: {ids.Length}";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("ctx.Request.Query[\"ids\"]");
        generated.Should().Contain("ToArray()");
    }

    [Fact]
    public async Task Nullable_Query_Parameter_Allows_Missing()
    {
        const string Source = """
                              using ErrorOr;

                              public static class Api
                              {
                                  [Get("/search")]
                                  public static ErrorOr<string> Search(string? query) => query ?? "all";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        // Nullable query parameters use default when missing, not BindFail
        generated.Should().Contain("= default");
    }

    [Fact]
    public async Task Query_And_Header_Parameters_With_Default_Values_Use_Defaults_When_Missing()
    {
        const string Source = """
                              using System;
                              using ErrorOr;
                              using Microsoft.AspNetCore.Mvc;

                              public static class Api
                              {
                                  [Get("/search")]
                                  public static ErrorOr<string> Search(
                                      bool fail = false,
                                      int page = 1,
                                      string sort = "asc",
                                      Guid id = default,
                                      decimal rate = 1.5m,
                                      int? limit = 50,
                                      [FromHeader(Name = "X-Page")] int headerPage = 7)
                                      => $"{fail}:{page}:{sort}:{id}:{rate}:{limit}:{headerPage}";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().NotContain("\"is required\"");
        generated.Should().Contain("p0 = false;");
        generated.Should().Contain("p1 = 1;");
        generated.Should().Contain("p2 = \"asc\";");
        generated.Should().Contain("p3 = default(global::System.Guid);");
        generated.Should().Contain("p4 = 1.5M;");
        generated.Should().Contain("p5 = 50;");
        generated.Should().Contain("p6 = 7;");
    }

    [Fact]
    public async Task AsParameters_Record_Ctor_Defaults_Apply_While_Init_Property_Remains_Required()
    {
        const string Source = """
                              using ErrorOr;
                              using Microsoft.AspNetCore.Http;

                              public record Filter(int Page = 1, bool Active = true)
                              {
                                  public int RequiredProp { get; init; } = 99;
                              }

                              public static class Api
                              {
                                  [Get("/filter")]
                                  public static ErrorOr<string> List([AsParameters] Filter filter)
                                      => $"{filter.Page}:{filter.Active}:{filter.RequiredProp}";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("p0_c0 = 1;");
        generated.Should().Contain("p0_c1 = true;");
        generated.Should().Contain("BindFail(\"RequiredProp\", \"is required\")");
    }
}
