using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace ErrorOrX.Generators.Tests;

/// <summary>
///     EOE037 runs over code compiled against the real ErrorOrX assembly, so <c>Value</c> is the compiler-generated
///     union property and the pattern forms are the ones the C# 15 compiler binds.
/// </summary>
public class ErrorOrValueAccessAnalyzerTests
{
    private const string Reads = """
                                 using System;
                                 using System.Threading.Tasks;
                                 using ErrorOr;

                                 public static class Reads
                                 {
                                     public static object AsObject(ErrorOr<int> result) => result.Value;

                                     public static string Interpolated(ErrorOr<int> result) => $"value: {result.Value}";

                                     public static void Logged(ErrorOr<int> result) => Console.WriteLine(result.Value);

                                     public static string Json(ErrorOr<int> result) => System.Text.Json.JsonSerializer.Serialize(result.Value);

                                     public static string? Conditional(ErrorOr<int>? result) => result?.Value?.ToString();

                                     public static object InsideNullable(ErrorOr<int>? result) => result.Value.Value;

                                     public static async Task<object> Awaited(Task<ErrorOr<string>> pending) => (await pending).Value;

                                     public static object Generic<T>(ErrorOr<T> result) => result.Value;

                                     public static Success<int>? AsCase(ErrorOr<int> result) => result.Value as Success<int>;
                                 }
                                 """;

    private const string Silent = """
                                  using ErrorOr;

                                  public static class Silent
                                  {
                                      public static int Switch(ErrorOr<int> result) => result switch
                                      {
                                          Success<int> success => success.Value,
                                          Failure failure => failure.Errors.Count,
                                          null => -1
                                      };

                                      public static bool PropertyPattern(ErrorOr<int> result) => result is { Value: Failure };

                                      public static int IsPatternOnValue(ErrorOr<int> result) =>
                                          result.Value is Success<int> success ? success.Value : 0;

                                      public static bool ConditionalIsPatternOnValue(ErrorOr<int>? result) =>
                                          result?.Value is Success<int>;

                                      public static string SwitchOnValue(ErrorOr<int> result) => result.Value switch
                                      {
                                          Success<int> => "success",
                                          Failure => "failure",
                                          _ => "default"
                                      };

                                      public static string SwitchStatementOnValue(ErrorOr<int> result)
                                      {
                                          switch (result.Value)
                                          {
                                              case Success<int>:
                                                  return "success";
                                              default:
                                                  return "other";
                                          }
                                      }

                                      public static bool NotNull(ErrorOr<int> result) => result.Value is not null;

                                      public static int Typed(ErrorOr<int> result) => result.SuccessValue;

                                      public static int Deconstructed(ErrorOr<int> result) =>
                                          result is Success<int>(var value) ? value : 0;

                                      public static object? Boxed(ErrorOr<int> result) => ((System.Runtime.CompilerServices.IUnion)result).Value;

                                      public static int? NullableValue(ErrorOr<int>? result) => result.HasValue ? result.Value.SuccessValue : null;

                                      public static string Name(ErrorOr<int> result) => nameof(result.Value);
                                  }
                                  """;

    [Fact]
    public async Task Reports_Every_Read_Of_The_Union_Value_Outside_A_Pattern()
    {
        var diagnostics = await AnalyzeAsync(Reads);

        diagnostics.Should().AllSatisfy(static d =>
        {
            d.Id.Should().Be("EOE037");
            d.Severity.Should().Be(DiagnosticSeverity.Warning);
            d.Location.SourceTree!.GetText().ToString(d.Location.SourceSpan).Should().Be("Value");
        });
        diagnostics.Select(EnclosingMethod).Should().Equal(
            "AsObject", "Interpolated", "Logged", "Json", "Conditional", "InsideNullable", "Awaited", "Generic",
            "AsCase");
    }

    [Fact]
    public async Task Message_Names_The_Receiver_And_The_Replacements()
    {
        var diagnostics = await AnalyzeAsync(Reads);

        diagnostics[0].GetMessage(CultureInfo.InvariantCulture).Should().Be(
            "'ErrorOr<int>.Value' is the case the union holds (Success<T> or Failure) as object, not the success value. " +
            "Use SuccessValue for the value, or switch over Success<T> and Failure.");
    }

    [Fact]
    public async Task Stays_Silent_On_Patterns_Typed_Members_And_Other_Value_Properties()
    {
        var diagnostics = await AnalyzeAsync(Silent);

        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public async Task Stays_Silent_Without_ErrorOr()
    {
        const string Source = """
                              public readonly struct ErrorOr<T> { public object Value => 1; }
                              public static class Other { public static object Read(ErrorOr<int> r) => r.Value; }
                              """;

        var diagnostics = await AnalyzeAsync(Source, referenceErrorOr: false);

        diagnostics.Should().BeEmpty();
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string source, bool referenceErrorOr = true)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var tree = CSharpSyntaxTree.ParseText(
            source,
            new CSharpParseOptions(LanguageVersion.CSharp15),
            cancellationToken: cancellationToken);

        var references = Basic.Reference.Assemblies.Net110.References.All.Cast<MetadataReference>();
        if (referenceErrorOr)
            references = references.Append(MetadataReference.CreateFromFile(typeof(Error).Assembly.Location));

        var probe = CSharpCompilation.Create("EOE037Probe", [tree], references);
        var compilation = probe.WithOptions(probe.Options
            .WithOutputKind(OutputKind.DynamicallyLinkedLibrary)
            .WithNullableContextOptions(NullableContextOptions.Enable));

        compilation.GetDiagnostics(cancellationToken)
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .Should().BeEmpty();

        var diagnostics = await compilation
            .WithAnalyzers([new ErrorOrValueAccessAnalyzer()])
            .GetAnalyzerDiagnosticsAsync(cancellationToken);

        return [.. diagnostics.OrderBy(static d => d.Location.SourceSpan.Start)];
    }

    private static string EnclosingMethod(Diagnostic diagnostic)
    {
        return diagnostic.Location.SourceTree!.GetRoot()
            .FindNode(diagnostic.Location.SourceSpan)
            .AncestorsAndSelf()
            .OfType<MethodDeclarationSyntax>()
            .First()
            .Identifier.Text;
    }
}
