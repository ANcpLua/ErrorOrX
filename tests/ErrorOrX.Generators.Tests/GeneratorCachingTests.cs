using Microsoft.CodeAnalysis;
using Xunit.Sdk;

namespace ErrorOrX.Generators.Tests;

/// <summary>
///     Tests that verify the generator properly caches its outputs between compilations.
/// </summary>
public class GeneratorCachingTests : GeneratorTestBase
{
    [Fact]
    public async Task Generator_Emits_Shared_Attributes_File()
    {
        const string Source = """
                              using ErrorOr;

                              namespace AttributeTest;

                              public static class TestEndpoints
                              {
                                  [Get("/test")]
                                  public static ErrorOr<string> Get() => "test";
                              }
                              """;

        using var result = await RunAsync(Source);

        var attributes = result.Files.First(static f => f.HintName == "ErrorOrEndpointAttributes.Mappings.g.cs");
        await Snapshot.MatchAsync($"--- {attributes.HintName}\n{attributes.Content.TrimEnd()}\n");
    }

    [Fact]
    public async Task Generator_Produces_Clean_Output()
    {
        const string Source = """
                              using ErrorOr;


                              namespace CleanTest;

                              public static class CleanEndpoints
                              {
                                  [Get("/clean")]
                                  public static ErrorOr<string> Get() => "clean";
                              }
                              """;

        using var result = await RunAsync(Source);

        result.IsClean();
    }

    [Fact]
    public async Task Generator_Compiles_Without_Errors()
    {
        const string Source = """
                              using ErrorOr;


                              namespace CompileTest;

                              public static class CompilableEndpoints
                              {
                                  [Get("/compile")]
                                  public static ErrorOr<int> Get() => 42;
                              }
                              """;

        using var result = await RunAsync(Source);

        result.Compiles();
    }

    [Fact]
    public async Task Generator_Caches_Output_When_Source_Unchanged()
    {
        const string Source = """
                              using ErrorOr;


                              namespace CachingTest;

                              public static class TestEndpoints
                              {
                                  [Get("/cached")]
                                  public static ErrorOr<string> Get() => "cached";
                              }
                              """;

        using var result = await RunAsync(Source);

        // Lock every tracked pipeline step by name. EndpointBindingFlow is downstream of
        // ErrorOrContext, so a non-value-equatable ErrorOrContext would also break it — but
        // asserting ErrorOrContext directly guards the exact step the original caching bug
        // regressed.
        result.IsCached("ErrorOrContext");
        result.IsCached("EndpointBindingFlow");
    }

    [Fact]
    public async Task ValidationResolver_Emits_And_Compiles_When_ValidationOptions_Is_Present()
    {
        const string Source = """
                              using System.ComponentModel.DataAnnotations;
                              using ErrorOr;

                              namespace ValidationCompileTest;

                              public sealed record CreateWidget([property: Required] [property: StringLength(50)] string Name);

                              public static class WidgetEndpoints
                              {
                                  [Post("/widgets")]
                                  public static ErrorOr<string> Create(CreateWidget request) => request.Name;
                              }
                              """;

        using var result = await RunWithValidationResolverAsync(Source);

        result.Produces("ErrorOrValidationResolver.g.cs").Compiles();
    }

    [Fact]
    public void Compiles_Fails_When_Emitted_Source_Has_Compilation_Error()
    {
        var act = static () =>
        {
            using var result = GeneratorRunner.Run<BrokenSourceGenerator>(
                "public static class Input { }",
                [],
                TestContext.Current.CancellationToken);

            result.Compiles();
        };

        act.Should().Throw<FailException>()
            .Which.Message.Should().Contain("CS0246").And.Contain("Broken.g.cs");
    }

    private sealed class BrokenSourceGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            context.RegisterPostInitializationOutput(static ctx =>
                ctx.AddSource("Broken.g.cs", "public static class Broken { public static MissingType Foo() => default!; }"));
        }
    }
}
