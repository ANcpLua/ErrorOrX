using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace ErrorOr.Generators;

/// <summary>
///     Incremental generator pipeline combinators used by ErrorOrEndpointGenerator and OpenApiTransformerGenerator.
/// </summary>
internal static class PipelineExtensions
{
    public static IncrementalValueProvider<EquatableArray<TSource>> CollectAsEquatableArray<TSource>(
        this IncrementalValuesProvider<TSource> source)
        where TSource : IEquatable<TSource>
    {
        return source.Collect().Select(static (x, _) => x.AsEquatableArray());
    }

    public static IncrementalValuesProvider<TSource> WhereNotNull<TSource>(
        this IncrementalValuesProvider<TSource?> source)
        where TSource : struct
    {
        return source
            .Where(static x => x is not null)
            .Select(static (x, _) => x ?? throw new InvalidOperationException("Unexpected null value in WhereNotNull"));
    }

    public static IncrementalValuesProvider<DiagnosticFlow<TResult>> SelectFlow<TSource, TResult>(
        this IncrementalValuesProvider<TSource> source,
        Func<TSource, CancellationToken, DiagnosticFlow<TResult>> selector)
    {
        return source.Select(selector);
    }

    public static IncrementalValuesProvider<T> ReportAndContinue<T>(
        this IncrementalValuesProvider<DiagnosticFlow<T>> source,
        IncrementalGeneratorInitializationContext context)
    {
        context.RegisterSourceOutput(
            source.SelectMany(static (flow, _) => flow.Diagnostics.IsEmpty
                ? ImmutableArray<DiagnosticInfo>.Empty
                : flow.Diagnostics.AsImmutableArray()),
            static (spc, diagnostic) =>
            {
                if (!diagnostic.IsDefault)
                    spc.ReportDiagnostic(diagnostic.ToDiagnostic());
            });

        return source.SelectMany(static (flow, _) => flow is { IsSuccess: true, Value: { } value }
            ? [value]
            : ImmutableArray<T>.Empty);
    }

    public static IncrementalValueProvider<bool> IsToggleEnabled(
        this IncrementalValueProvider<AnalyzerConfigOptionsProvider> provider,
        string propertyName,
        bool defaultValue = true)
    {
        var key = "build_property." + propertyName;
        return provider.Select((options, _) =>
        {
            if (!options.GlobalOptions.TryGetValue(key, out var text) || string.IsNullOrWhiteSpace(text))
                return defaultValue;

            var normalized = text.Trim();
            if (bool.TryParse(normalized, out var parsed))
                return parsed;

            return normalized switch
            {
                "1" => true,
                "0" => false,
                _ => defaultValue
            };
        });
    }
}
