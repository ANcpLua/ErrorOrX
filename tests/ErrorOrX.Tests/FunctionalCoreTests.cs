namespace ErrorOrX.Tests;

/// <summary>
///     ANcpLua.Fprog.Analyzers holds every type marked <c>[Fprog.FunctionalCore]</c> to its functional rules (pure,
///     immutable, total) and fails the build on a finding. Removing a mark takes the type out of those checks without
///     any diagnostic, so this test pins which runtime types carry it. ErrorOr&lt;TValue&gt;, Success&lt;TValue&gt; and
///     Failure are not core on purpose: the empty union and invalid arguments throw, and the async and void
///     members belong to the shell (CHANGELOG, 7.0.0).
/// </summary>
public class FunctionalCoreTests
{
    [Fact]
    public void FunctionalCore_MarksExactlyTheErrorAndMarkerTypes()
    {
        var coreTypes = typeof(Error).Assembly.GetTypes()
            .Where(static type => type.GetCustomAttributes(inherit: false)
                .Any(static attribute => attribute.GetType().FullName == "Fprog.FunctionalCoreAttribute"))
            .Select(static type => type.FullName)
            .Order(StringComparer.Ordinal);

        coreTypes.Should().Equal(
            "ErrorOr.Created",
            "ErrorOr.Deleted",
            "ErrorOr.Error",
            "ErrorOr.ErrorType",
            "ErrorOr.Result",
            "ErrorOr.Success",
            "ErrorOr.Updated");
    }
}
