namespace ErrorOrX.Generators.Tests;

/// <summary>
///     Tests for explicit attribute bindings — <c>[FromBody]</c>, <c>[FromServices]</c>,
///     <c>[FromKeyedServices]</c>, <c>[FromRoute]</c>, <c>[FromQuery]</c>, <c>[FromHeader]</c>.
///     Verifies that explicit attributes override inference and that <c>Name = "..."</c>
///     overrides the parameter name on the bound source.
/// </summary>
public class ParameterBindingExplicitAttributeTests : GeneratorTestBase
{
    [Fact]
    public async Task FromKeyedServices_Binds_With_Key()
    {
        const string Source = """
                              using ErrorOr;
                              using Microsoft.Extensions.DependencyInjection;

                              public interface ICache { string Get(string key); }

                              public static class Api
                              {
                                  [Get("/cached")]
                                  public static ErrorOr<string> Handler([FromKeyedServices("redis")] ICache cache)
                                      => cache.Get("key");
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("GetRequiredKeyedService<global::ICache>(\"redis\")");
    }

    [Fact]
    public async Task FromBody_Attribute_Forces_Body_Binding()
    {
        const string Source = """
                              using ErrorOr;
                              using Microsoft.AspNetCore.Mvc;
                              using System.Text.Json.Serialization;
                              using Microsoft.AspNetCore.Http;

                              public record Payload(string Data);

                              public static class Api
                              {
                                  [Get("/test")]
                                  public static ErrorOr<string> Handler([FromBody] Payload payload) => payload.Data;
                              }

                              [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
                              [JsonSerializable(typeof(Payload))]
                              [JsonSerializable(typeof(ProblemDetails))]
                              [JsonSerializable(typeof(HttpValidationProblemDetails))]
                              internal partial class TestJsonContext : JsonSerializerContext { }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("ReadFromJsonAsync<global::Payload>");
    }

    [Fact]
    public async Task FromServices_Attribute_Forces_Service_Binding()
    {
        const string Source = """
                              using ErrorOr;
                              using Microsoft.AspNetCore.Mvc;

                              public class MyHelper { public string Help() => "help"; }

                              public static class Api
                              {
                                  [Get("/test")]
                                  public static ErrorOr<string> Handler([FromServices] MyHelper helper) => helper.Help();
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("GetRequiredService<global::MyHelper>");
    }

    [Fact]
    public async Task FromRoute_Attribute_Forces_Route_Binding()
    {
        const string Source = """
                              using ErrorOr;
                              using Microsoft.AspNetCore.Mvc;

                              public static class Api
                              {
                                  [Get("/items/{itemId}")]
                                  public static ErrorOr<string> Handler([FromRoute(Name = "itemId")] int id) => $"Item {id}";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("TryGetRouteValue(ctx, \"itemId\"");
    }

    [Fact]
    public async Task FromQuery_Attribute_With_Name_Uses_Custom_Key()
    {
        const string Source = """
                              using ErrorOr;
                              using Microsoft.AspNetCore.Mvc;

                              public static class Api
                              {
                                  [Get("/search")]
                                  public static ErrorOr<string> Handler([FromQuery(Name = "q")] string searchTerm) => searchTerm;
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("TryGetQueryValue(ctx, \"q\"");
    }

    [Fact]
    public async Task FromHeader_Binds_From_Headers()
    {
        const string Source = """
                              using ErrorOr;
                              using Microsoft.AspNetCore.Mvc;

                              public static class Api
                              {
                                  [Get("/test")]
                                  public static ErrorOr<string> Handler([FromHeader(Name = "X-Api-Key")] string apiKey) => apiKey;
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("ctx.Request.Headers.TryGetValue(\"X-Api-Key\"");
    }

    [Fact]
    public async Task Nullable_Services_And_KeyedServices_Use_GetService_And_Format_Keys()
    {
        const string Source = """
                              using ErrorOr;
                              using Microsoft.Extensions.DependencyInjection;

                              public enum CacheTier { Primary, Secondary }
                              public interface ICache { string Get(string key); }
                              public sealed class MarkerKey;

                              public static class Api
                              {
                                  [Get("/cached")]
                                  public static ErrorOr<string> Handler(
                                      ICache? optional,
                                      [FromKeyedServices(CacheTier.Primary)] ICache primary,
                                      [FromKeyedServices(typeof(MarkerKey))] ICache? typed,
                                      [FromKeyedServices("quoted\"key")] ICache? quoted)
                                      => primary.Get("k");
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("GetService<global::ICache>()");
        generated.Should().Contain("GetRequiredKeyedService<global::ICache>((global::CacheTier)(0))");
        generated.Should().Contain("GetKeyedService<global::ICache>(typeof(global::MarkerKey))");
        generated.Should().Contain("GetKeyedService<global::ICache>(\"quoted\\\"key\")");
    }

    [Fact]
    public async Task Enum_Parameters_Emit_AotSafe_Enum_TryParse_Across_Sources()
    {
        const string Source = """
                              using ErrorOr;
                              using Microsoft.AspNetCore.Mvc;

                              public enum SortOrder { Asc, Desc }

                              public static class Api
                              {
                                  [Get("/orders/{order}")]
                                  public static ErrorOr<string> Handler(
                                      SortOrder order,
                                      SortOrder direction = SortOrder.Asc,
                                      SortOrder[]? filters = null,
                                      [FromHeader(Name = "X-Order")] SortOrder? headerOrder = null)
                                      => $"{order}:{direction}";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("global::System.Enum.TryParse<global::SortOrder>(p0Raw, ignoreCase: true, out var p0)");
        generated.Should().Contain("global::System.Enum.TryParse<global::SortOrder>(p1Raw, ignoreCase: true, out var p1Temp)");
        generated.Should().Contain("global::System.Enum.TryParse<global::SortOrder>(item, ignoreCase: true, out var parsedItem)");
        generated.Should().Contain("p2List.ToArray()");
    }

    [Fact]
    public async Task FromHeader_And_FromForm_Forward_Custom_TryParse_And_Collections()
    {
        const string Source = """
                              using ErrorOr;
                              using Microsoft.AspNetCore.Mvc;

                              public readonly record struct CustomCode(string Value)
                              {
                                  public static bool TryParse(string? s, out CustomCode result)
                                  {
                                      result = new CustomCode(s ?? "");
                                      return !string.IsNullOrEmpty(s);
                                  }
                              }

                              public sealed record UploadForm(CustomCode Code, string[] Tags);

                              public static class Api
                              {
                                  [Post("/upload")]
                                  public static ErrorOr<string> Handler(
                                      [FromHeader(Name = "X-Code")] CustomCode headerCode,
                                      [FromForm] UploadForm upload,
                                      [FromHeader(Name = "X-Tags")] string[]? headerTags = null)
                                      => $"{headerCode.Value}:{upload.Code.Value}:{upload.Tags.Length}";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("global::CustomCode.TryParse(p0Raw.ToString(), out var p0Temp)");
        generated.Should().Contain("global::CustomCode.TryParse(p1_f0Raw.ToString(), out var p1_f0Temp)");
        generated.Should().NotContain("if (!false)");
    }

    [Fact]
    public async Task Optional_And_Defaulted_Route_Parameters_Emit_Fallback_Assignment()
    {
        const string Source = """
                              using ErrorOr;

                              public static class Api
                              {
                                  [Get("/items/{id:int?}/{slug?}")]
                                  public static ErrorOr<string> Handler(int id = 1, string slug = "home")
                                      => $"{id}:{slug}";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Diagnostics.Should().BeEmpty();
        var generated = result.Files.First(static f => f.HintName == "ErrorOrEndpointMappings.cs").Content;
        generated.Should().Contain("p0 = 1;");
        generated.Should().Contain("p1 = \"home\";");
        generated.Should().Contain("Handler(p0.Value, p1!)");
    }
}
