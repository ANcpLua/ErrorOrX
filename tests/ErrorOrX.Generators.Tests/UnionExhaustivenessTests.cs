using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ErrorOrX.Generators.Tests;

/// <summary>
///     Verifies that the C# 15 compiler reports CS8509 for a switch expression over <see cref="ErrorOr{TValue}" />
///     that misses a union case, and stays silent when every case and <see langword="null" /> are handled.
/// </summary>
public class UnionExhaustivenessTests
{
    private const string Source = """
                                  using ErrorOr;

                                  public static class Uses
                                  {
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
    public void Compiler_ReportsCS8509_ForASwitchExpressionThatMissesTheFailureCase()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var tree = CSharpSyntaxTree.ParseText(
            Source,
            new CSharpParseOptions(LanguageVersion.CSharp15),
            cancellationToken: cancellationToken);

        var probe = CSharpCompilation.Create("UnionExhaustivenessProbe", [tree], TestReferences.ForTypes(typeof(Error)));
        var compilation = probe.WithOptions(probe.Options
            .WithOutputKind(OutputKind.DynamicallyLinkedLibrary)
            .WithNullableContextOptions(NullableContextOptions.Enable));

        var compilerDiagnostics = compilation.GetDiagnostics(cancellationToken);
        compilerDiagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();

        compilerDiagnostics
            .Where(static d => d.Severity >= DiagnosticSeverity.Warning)
            .Select(static d => (d.Id, Method: EnclosingMethod(d)))
            .Should().Equal(("CS8509", "MissingCase"));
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
