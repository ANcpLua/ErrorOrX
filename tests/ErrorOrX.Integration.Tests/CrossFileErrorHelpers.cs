namespace ErrorOrX.Integration.Tests;

/// <summary>
///     Separate source file (different SyntaxTree from IntegrationTestApp.cs) to exercise
///     cross-file error inference without throwing "Syntax node is not within syntax tree".
/// </summary>
public static class CrossFileErrorHelpers
{
    public static readonly Error MissingItem = Error.NotFound("CrossFile.Missing", "Missing item");

    public static ErrorOr<string> Lookup(int id)
    {
        return id <= 0 ? BuildMissingError() : $"found-{id}";
    }

    private static Error BuildMissingError() => MissingItem;
}
