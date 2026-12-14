using System.Reflection;

namespace ErrorOrX.Generators.Tests;

/// <summary>
///     Compares a test's output with its approved file <c>Snapshots/{TestClass}.{TestMethod}.verified.txt</c>.
///     A missing or different file fails the test and writes the output next to it as <c>.received.txt</c>;
///     moving that file over the <c>.verified.txt</c> approves it.
/// </summary>
internal static class Snapshot
{
    /// <summary>The test project's <c>Snapshots</c> folder, which the project file passes in as assembly metadata.</summary>
    public static string Directory { get; } = typeof(Snapshot).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(static attribute => attribute.Key == "SnapshotDirectory")
        .Value!;

    public static async Task MatchAsync(string actual)
    {
        var context = TestContext.Current;
        var className = context.TestClass?.TestClassName
                        ?? throw new InvalidOperationException("Snapshot.MatchAsync runs inside a test.");
        var name = $"{className[(className.LastIndexOf('.') + 1)..]}.{context.TestMethod!.MethodName}";
        var verifiedPath = Path.Combine(Directory, name + ".verified.txt");
        var receivedPath = Path.Combine(Directory, name + ".received.txt");
        var received = actual.ReplaceLineEndings("\n");

        if (File.Exists(verifiedPath))
        {
            var verified = await File.ReadAllTextAsync(verifiedPath, context.CancellationToken);
            if (string.Equals(verified.ReplaceLineEndings("\n"), received, StringComparison.Ordinal))
            {
                File.Delete(receivedPath);
                return;
            }
        }

        await File.WriteAllTextAsync(receivedPath, received, context.CancellationToken);
        Assert.Fail(File.Exists(verifiedPath)
            ? $"The output differs from {verifiedPath}. Compare {receivedPath} with it and move that file over it to approve."
            : $"{verifiedPath} does not exist. Review {receivedPath} and rename it to approve.");
    }
}
