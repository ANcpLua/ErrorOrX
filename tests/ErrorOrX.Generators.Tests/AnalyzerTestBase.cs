using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace ErrorOrX.Generators.Tests;

/// <summary>
///     Minimal analyzer test helper supporting <c>{|DiagnosticId:span|}</c> inline markup.
/// </summary>
public abstract class AnalyzerTestBase<TAnalyzer>
    where TAnalyzer : DiagnosticAnalyzer, new()
{
    private static readonly Regex s_markupRegex = new(
        @"\{\|(?<id>[A-Za-z0-9_]+):(?<text>[^|}]*)\|\}",
        RegexOptions.Compiled | RegexOptions.ExplicitCapture,
        TimeSpan.FromSeconds(1));

    protected static async Task VerifyAsync(string markedSource)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (source, expected) = ParseMarkup(markedSource.ReplaceLineEndings("\n"));

        var tree = CSharpSyntaxTree.ParseText(
            source,
            new CSharpParseOptions(LanguageVersion.CSharp15),
            cancellationToken: cancellationToken);

        var probe = CSharpCompilation.Create("AnalyzerTestAssembly", [tree], TestReferences.Net11Core);
        var compilation = probe.WithOptions(probe.Options
            .WithOutputKind(OutputKind.DynamicallyLinkedLibrary)
            .WithNullableContextOptions(NullableContextOptions.Enable));

        var actual = (await compilation
                .WithAnalyzers([new TAnalyzer()])
                .GetAnalyzerDiagnosticsAsync(cancellationToken))
            .OrderBy(static d => d.Location.SourceSpan.Start)
            .ThenBy(static d => d.Id, StringComparer.Ordinal)
            .Select(static d => (d.Id, d.Location.SourceSpan))
            .ToList();

        actual.Should().Equal(expected);
    }

    private static (string Source, List<(string Id, TextSpan Span)> Expected) ParseMarkup(string marked)
    {
        var sb = new StringBuilder(marked.Length);
        var expected = new List<(string Id, TextSpan Span)>();
        var cursor = 0;

        foreach (Match match in s_markupRegex.Matches(marked))
        {
            sb.Append(marked, cursor, match.Index - cursor);
            var spanStart = sb.Length;
            var text = match.Groups["text"].Value;
            sb.Append(text);
            expected.Add((match.Groups["id"].Value, new TextSpan(spanStart, text.Length)));
            cursor = match.Index + match.Length;
        }

        sb.Append(marked, cursor, marked.Length - cursor);
        return (sb.ToString(), expected);
    }
}
