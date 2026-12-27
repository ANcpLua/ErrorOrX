using System.Collections;
using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ErrorOrX.Generators.Tests;

public sealed record GeneratedFile(string HintName, string Content);

/// <summary>
///     Runs an incremental generator twice on identical compilations so tests can inspect
///     emitted files, diagnostics, and second-run incremental caching behavior.
/// </summary>
internal static class GeneratorRunner
{
    public static GeneratorResult Run<TGenerator>(
        string source,
        Type[] additionalTypes,
        CancellationToken cancellationToken)
        where TGenerator : IIncrementalGenerator, new()
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp15, DocumentationMode.Diagnose);
        var tree = CSharpSyntaxTree.ParseText(source, parseOptions, cancellationToken: cancellationToken);
        var references = TestReferences.ForTypes(additionalTypes);

        var probe = CSharpCompilation.Create("TestAssembly", [tree], references);
        var compilation = probe.WithOptions(probe.Options
            .WithOutputKind(OutputKind.DynamicallyLinkedLibrary)
            .WithNullableContextOptions(NullableContextOptions.Enable)
            .WithAllowUnsafe(true));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new TGenerator().AsSourceGenerator()],
            parseOptions: parseOptions,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

        driver = driver.RunGenerators(compilation, cancellationToken);
        var firstRun = driver.GetRunResult();

        var secondCompilation = CSharpCompilation.Create(
            compilation.AssemblyName,
            compilation.SyntaxTrees,
            compilation.References,
            compilation.Options);

        driver = driver.RunGenerators(secondCompilation, cancellationToken);
        var secondRun = driver.GetRunResult();

        return new GeneratorResult(firstRun, secondRun, typeof(TGenerator));
    }
}

public sealed class GeneratorResult : IDisposable
{
    private static readonly Type[] s_forbiddenRoslynTypes =
    [
        typeof(ISymbol),
        typeof(Compilation),
        typeof(SemanticModel),
        typeof(SyntaxNode),
        typeof(SyntaxTree),
        typeof(IOperation)
    ];

    private static readonly string[] s_infrastructureStepPatterns =
    [
        "RegisterSourceOutput",
        "RegisterImplementationSourceOutput",
        "RegisterPostInitializationOutput",
        "SourceOutput",
        "Compilation",
        "ForAttributeWithMetadataName",
        "compilationAndGroupedNodes",
        "compilationUnit"
    ];

    private readonly List<string> _failures = [];
    private readonly GeneratorDriverRunResult _firstRun;
    private readonly Type _generatorType;
    private readonly GeneratorDriverRunResult _secondRun;
    private bool _disposed;

    internal GeneratorResult(
        GeneratorDriverRunResult firstRun,
        GeneratorDriverRunResult secondRun,
        Type generatorType)
    {
        _firstRun = firstRun;
        _secondRun = secondRun;
        _generatorType = generatorType;

        Files = firstRun.Results
            .SelectMany(static r => r.GeneratedSources)
            .Select(static s => new GeneratedFile(s.HintName, s.SourceText.ToString()))
            .ToList();

        Diagnostics = firstRun.Results
            .SelectMany(static r => r.Diagnostics)
            .ToList();
    }

    public IReadOnlyList<GeneratedFile> Files { get; }
    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    public GeneratedFile? this[string hintName] =>
        Files.FirstOrDefault(f => f.HintName.Equals(hintName, StringComparison.OrdinalIgnoreCase));

    public GeneratorResult Produces(string hintName)
    {
        if (this[hintName] is null)
        {
            var available = string.Join(", ", Files.Select(static f => f.HintName));
            _failures.Add($"Missing file '{hintName}'. Available files: [{available}]");
        }

        return this;
    }

    public GeneratorResult File(string hintName, Action<string> assert)
    {
        var file = this[hintName];
        if (file is null)
        {
            var available = string.Join(", ", Files.Select(static f => f.HintName));
            _failures.Add($"Missing file '{hintName}'. Available files: [{available}]");
            return this;
        }

        assert(file.Content);
        return this;
    }

    public GeneratorResult IsClean()
    {
        if (Diagnostics.Count > 0)
        {
            var list = string.Join("\n", Diagnostics.Select(static d => $"  {d.Id} ({d.Severity}): {d.GetMessage(CultureInfo.InvariantCulture)}"));
            _failures.Add($"Expected no diagnostics, but got {Diagnostics.Count}:\n{list}");
        }

        return this;
    }

    public GeneratorResult Compiles()
    {
        var errors = Diagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error).ToList();
        if (errors.Count > 0)
        {
            var list = string.Join("\n", errors.Select(static d => $"  {d.Id}: {d.GetMessage(CultureInfo.InvariantCulture)}"));
            _failures.Add($"Generator produced {errors.Count} error diagnostic(s):\n{list}");
        }

        return this;
    }

    public GeneratorResult IsCached(params string[] requiredStepNames)
    {
        var secondSteps = ExtractSteps(_secondRun);
        var observableSteps = secondSteps
            .Where(static kv => !IsInfrastructureStep(kv.Key))
            .OrderBy(static kv => kv.Key, StringComparer.Ordinal)
            .ToList();

        var violations = FindForbiddenTypes(_firstRun);
        var checkedViolations = requiredStepNames.Length > 0
            ? violations.Where(v => requiredStepNames.Any(req => MatchesStepName(v.StepName, req))).ToList()
            : violations;

        if (checkedViolations.Count > 0)
        {
            var detail = string.Join("\n", checkedViolations.Select(static v =>
                $"  [{v.StepName}] {v.Path}: {v.ForbiddenType.FullName}"));
            _failures.Add($"Forbidden Roslyn types found in cached pipeline outputs:\n{detail}");
        }

        foreach (var (stepName, steps) in observableSteps)
        {
            var uncached = steps
                .SelectMany(static s => s.Outputs)
                .Where(static o => o.Reason is not (IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged))
                .ToList();

            if (uncached.Count > 0)
            {
                var reasons = string.Join(", ", uncached.Select(static o => o.Reason.ToString()));
                _failures.Add($"Step '{stepName}' was not cached on second run ({uncached.Count} output(s): {reasons}).");
            }
        }

        foreach (var required in requiredStepNames)
        {
            if (!observableSteps.Any(kv => MatchesStepName(kv.Key, required)))
            {
                var available = string.Join(", ", observableSteps.Select(static kv => kv.Key));
                _failures.Add($"Required pipeline step '{required}' not found. Available: [{available}]");
            }
        }

        return this;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_failures.Count > 0)
        {
            Assert.Fail($"Generator '{_generatorType.Name}' failed {_failures.Count} assertion(s):\n" +
                        string.Join("\n\n", _failures));
        }
    }

    private static Dictionary<string, ImmutableArray<IncrementalGeneratorRunStep>> ExtractSteps(
        GeneratorDriverRunResult result)
    {
        return result.Results
            .SelectMany(static r => r.TrackedSteps)
            .GroupBy(static kv => kv.Key, StringComparer.Ordinal)
            .ToDictionary(
                static g => g.Key,
                static g => g.SelectMany(static kv => kv.Value).ToImmutableArray(),
                StringComparer.Ordinal);
    }

    private static bool IsInfrastructureStep(string stepName)
    {
        foreach (var pattern in s_infrastructureStepPatterns)
        {
            if (stepName.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool MatchesStepName(string stepName, string required)
    {
        return stepName.Equals(required, StringComparison.Ordinal) ||
               stepName.StartsWith(required + ".", StringComparison.Ordinal);
    }

    private static List<(string StepName, Type ForbiddenType, string Path)> FindForbiddenTypes(
        GeneratorDriverRunResult run)
    {
        var violations = new List<(string, Type, string)>();
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<(object Node, string Path, int Depth)>();

        foreach (var (stepName, steps) in run.Results
                     .SelectMany(static r => r.TrackedSteps)
                     .OrderBy(static kv => kv.Key, StringComparer.Ordinal))
        {
            visited.Clear();
            stack.Clear();

            foreach (var step in steps)
            {
                if (step.Outputs.IsDefault) continue;
                foreach (var (output, _) in step.Outputs)
                {
                    if (output is not null)
                        stack.Push((output, "Output", 0));
                }
            }

            while (stack.Count > 0 && violations.Count < 64)
            {
                var (node, path, depth) = stack.Pop();
                if (depth >= 64) continue;

                var type = node.GetType();
                if (!type.IsValueType && !visited.Add(node)) continue;

                if (IsForbidden(type))
                {
                    violations.Add((stepName, type, path));
                    continue;
                }

                if (IsLeafType(type)) continue;

                if (node is IEnumerable collection and not string &&
                    TryPushElements(collection, type, path, depth, stack))
                {
                    continue;
                }

                for (var current = type; current is not null && current != typeof(object); current = current.BaseType)
                {
                    foreach (var field in current.GetFields(
                                 BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                    {
                        if (IsLeafType(field.FieldType)) continue;
                        var value = field.GetValue(node);
                        if (value is not null)
                            stack.Push((value, $"{path}.{field.Name}", depth + 1));
                    }
                }
            }
        }

        return violations;
    }

    private static bool TryPushElements(
        IEnumerable collection,
        Type type,
        string path,
        int depth,
        Stack<(object Node, string Path, int Depth)> stack)
    {
        if (type.IsValueType &&
            type.GetProperty("IsDefault", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) is
            {
                CanRead: true, PropertyType: var propType
            } prop &&
            propType == typeof(bool) &&
            prop.GetIndexParameters().Length == 0 &&
            prop.GetValue(collection) is true)
        {
            return false;
        }

        IEnumerator enumerator;
        try
        {
            enumerator = collection.GetEnumerator();
        }
        catch (Exception ex) when (ex is InvalidOperationException or NullReferenceException or NotImplementedException or NotSupportedException)
        {
            return false;
        }

        try
        {
            var index = 0;
            while (enumerator.MoveNext())
            {
                if (enumerator.Current is { } element)
                    stack.Push((element, $"{path}[{index}]", depth + 1));
                index++;
            }

            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NullReferenceException or NotImplementedException or NotSupportedException)
        {
            return false;
        }
        finally
        {
            (enumerator as IDisposable)?.Dispose();
        }
    }

    private static bool IsForbidden(Type type) =>
        s_forbiddenRoslynTypes.Any(f => f.IsAssignableFrom(type));

    private static bool IsLeafType(Type type) =>
        type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) ||
        type == typeof(DateTime) || type == typeof(Guid) || type == typeof(TimeSpan) ||
        (Nullable.GetUnderlyingType(type) is { } underlying && IsLeafType(underlying));
}
