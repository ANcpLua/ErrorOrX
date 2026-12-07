using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace ErrorOrX.Generators.Tests;

/// <summary>
///     ErrorOr&lt;TValue&gt; is a C# 15 union, and the repository relies on two kinds of checks for every match over
///     it: the compiler's CS8509 for a switch expression that misses a case, and the union rules of
///     ANcpLua.Fprog.Analyzers (FP0404, FP0501, FP0502, FP0503), which Directory.Build.targets runs on every
///     project. These tests run the same analyzer DLL over code that uses the real ErrorOrX assembly, so a change
///     to the union or to the analyzer version that stops a rule from seeing ErrorOr&lt;TValue&gt; fails here.
/// </summary>
public class FprogUnionRulesTests
{
    private const string Source = """
                                  using ErrorOr;

                                  public static class Uses
                                  {
                                      public static ErrorOr<int> Empty() => default;

                                      public static string CatchAll(ErrorOr<int> result) => result switch
                                      {
                                          Success<int> => "success",
                                          _ => "other"
                                      };

                                      public static string Statement(ErrorOr<int> result)
                                      {
                                          switch (result)
                                          {
                                              case Success<int>:
                                                  return "success";
                                          }

                                          return "other";
                                      }

                                      public static bool PickOne(ErrorOr<int> result) => result is Failure;

                                      public static string Complete(ErrorOr<int> result) => result switch
                                      {
                                          Success<int> success => success.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                          Failure failure => failure.Errors[0].Code,
                                          null => "default"
                                      };

                                      public static string MissingCase(ErrorOr<int> result) => result switch
                                      {
                                          Success<int> => "success",
                                          null => "default"
                                      };
                                  }
                                  """;

    [Fact]
    public async Task UnionRules_ReportEachMisuseOfErrorOr_AndStaySilentOnACompleteSwitch()
    {
        var (_, analyzerDiagnostics) = await CompileAndAnalyzeAsync(Source);

        var findings = analyzerDiagnostics
            .Where(static d => d.Id.StartsWith("FP", StringComparison.Ordinal))
            .Select(static d => (d.Id, Method: EnclosingMethod(d)))
            .OrderBy(static f => f.Id, StringComparer.Ordinal);

        findings.Should().Equal(
            ("FP0404", "Empty"),
            ("FP0501", "CatchAll"),
            ("FP0502", "Statement"),
            ("FP0503", "PickOne"));
    }

    [Fact]
    public async Task Compiler_ReportsCS8509_ForASwitchExpressionThatMissesTheFailureCase()
    {
        var (compilerDiagnostics, _) = await CompileAndAnalyzeAsync(Source);

        compilerDiagnostics
            .Where(static d => d.Severity >= DiagnosticSeverity.Warning)
            .Select(static d => (d.Id, Method: EnclosingMethod(d)))
            .Should().Equal(("CS8509", "MissingCase"));
    }

    [Fact]
    public void Analyzers_LoadFromThePackageTheBuildReferences()
    {
        AnalyzerPath().Replace('\\', '/').Should().Contain("/ancplua.fprog.analyzers/");
        LoadAnalyzers().Should().NotBeEmpty();
    }

    private static async Task<(ImmutableArray<Diagnostic> Compiler, ImmutableArray<Diagnostic> Analyzers)>
        CompileAndAnalyzeAsync(string source)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var tree = CSharpSyntaxTree.ParseText(
            source,
            new CSharpParseOptions(LanguageVersion.CSharp15),
            cancellationToken: cancellationToken);

        var references = Basic.Reference.Assemblies.Net110.References.All
            .Cast<MetadataReference>()
            .Append(MetadataReference.CreateFromFile(typeof(Error).Assembly.Location));

        var probe = CSharpCompilation.Create("FprogUnionRulesProbe", [tree], references);
        var compilation = probe.WithOptions(probe.Options
            .WithOutputKind(OutputKind.DynamicallyLinkedLibrary)
            .WithNullableContextOptions(NullableContextOptions.Enable));

        var compilerDiagnostics = compilation.GetDiagnostics(cancellationToken);
        compilerDiagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();

        var analyzerDiagnostics = await compilation
            .WithAnalyzers(LoadAnalyzers())
            .GetAnalyzerDiagnosticsAsync(cancellationToken);

        return (compilerDiagnostics, analyzerDiagnostics);
    }

    private static ImmutableArray<DiagnosticAnalyzer> LoadAnalyzers()
    {
        var assembly = Assembly.LoadFrom(AnalyzerPath());

        return assembly.GetTypes()
            .Where(static t => !t.IsAbstract && typeof(DiagnosticAnalyzer).IsAssignableFrom(t) &&
                               t.GetCustomAttributes<DiagnosticAnalyzerAttribute>().Any())
            .Select(static t => (DiagnosticAnalyzer)Activator.CreateInstance(t)!)
            .ToImmutableArray();
    }

    private static string AnalyzerPath()
    {
        return typeof(FprogUnionRulesTests).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(static a => a.Key == "FprogAnalyzersPath")
            .Value!;
    }

    private static string EnclosingMethod(Diagnostic diagnostic)
    {
        var root = diagnostic.Location.SourceTree!.GetRoot();
        return root.FindNode(diagnostic.Location.SourceSpan)
            .AncestorsAndSelf()
            .OfType<MethodDeclarationSyntax>()
            .First()
            .Identifier.Text;
    }
}
