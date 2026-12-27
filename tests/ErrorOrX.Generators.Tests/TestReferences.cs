using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace ErrorOrX.Generators.Tests;

/// <summary>
///     Metadata references built from the running .NET 11 runtime's trusted platform assemblies,
///     avoiding any external reference-assembly package or runtime NuGet resolution.
/// </summary>
internal static class TestReferences
{
    /// <summary>
    ///     Core .NET 11 BCL assemblies from the <c>Microsoft.NETCore.App</c> shared framework directory.
    ///     Excludes ASP.NET Core, OpenAPI, Asp.Versioning, ErrorOrX, and test assemblies so individual
    ///     tests can opt into optional packages explicitly.
    /// </summary>
    public static ImmutableArray<MetadataReference> Net11Core { get; } = LoadNet11Core();

    public static ImmutableArray<MetadataReference> ForTypes(params Type[] types)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var builder = ImmutableArray.CreateBuilder<MetadataReference>(Net11Core.Length + types.Length);

        foreach (var reference in Net11Core)
        {
            if (reference is PortableExecutableReference { FilePath: { } path })
                seen.Add(path);
            builder.Add(reference);
        }

        foreach (var type in types)
        {
            var location = type.Assembly.Location;
            if (!string.IsNullOrEmpty(location) && seen.Add(location))
                builder.Add(MetadataReference.CreateFromFile(location));
        }

        return builder.ToImmutable();
    }

    private static ImmutableArray<MetadataReference> LoadNet11Core()
    {
        var coreDir = Path.GetDirectoryName(typeof(object).Assembly.Location)
                      ?? throw new InvalidOperationException("Unable to locate core runtime directory.");

        var tpa = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")
                  ?? throw new InvalidOperationException("TRUSTED_PLATFORM_ASSEMBLIES is unavailable.");

        var builder = ImmutableArray.CreateBuilder<MetadataReference>();
        foreach (var path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(Path.GetDirectoryName(path), coreDir, StringComparison.OrdinalIgnoreCase))
                builder.Add(MetadataReference.CreateFromFile(path));
        }

        return builder.ToImmutable();
    }
}
