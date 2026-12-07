using System.Runtime.CompilerServices;

namespace ErrorOrX.Tests.ErrorOr;

/// <summary>
///     <c>default(ErrorOr&lt;TValue&gt;)</c> and <c>new ErrorOr&lt;TValue&gt;()</c> hold no case. That value is a bug:
///     every member throws <see cref="InvalidOperationException" /> on it, except Equals, GetHashCode and ToString,
///     which must not throw. This file creates the empty union on purpose, so `.editorconfig` switches FP0404 off for
///     it alone; everywhere else in the repository FP0404 fails the build at such an expression.
/// </summary>
public class ErrorOrDefaultTests
{
    private const string UninitializedMessage = "*Access on default(ErrorOr*) is invalid*";

    // Until 6.0.0 the parameterless constructor threw. A C# 15 union constructor must chain to a generated one
    // through this(...) (CS9375), so 7.0.0 cannot throw there: `new ErrorOr<int>()` is the empty union, like
    // default, and the first member access throws instead.
    [Fact]
    public void NewWithoutArguments_IsTheEmptyUnion_AndThrowsOnFirstAccess()
    {
        // Act
        var result = new ErrorOr<int>();

        // Assert
        result.Should().Be(default(ErrorOr<int>));
        ((IUnion)result).Value.Should().BeNull();
        var act = () => result.IsError;
        act.Should().ThrowExactly<InvalidOperationException>().WithMessage(UninitializedMessage);
    }

    [Fact]
    public void Default_WhenAccessingIsError_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var result = default(ErrorOr<int>);

        // Act
        var act = () => result.IsError;

        // Assert
        act.Should().ThrowExactly<InvalidOperationException>().WithMessage(UninitializedMessage);
    }

    [Fact]
    public void Default_WhenAccessingAnyAccessor_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var result = default(ErrorOr<int>);

        // Act & Assert
        FluentActions.Invoking(() => result.IsSuccess).Should().ThrowExactly<InvalidOperationException>()
            .WithMessage(UninitializedMessage);
        FluentActions.Invoking(() => result.SuccessValue).Should().ThrowExactly<InvalidOperationException>()
            .WithMessage(UninitializedMessage);
        FluentActions.Invoking(() => result.Errors).Should().ThrowExactly<InvalidOperationException>()
            .WithMessage(UninitializedMessage);
        FluentActions.Invoking(() => result.ErrorsOrEmpty).Should().ThrowExactly<InvalidOperationException>()
            .WithMessage(UninitializedMessage);
        FluentActions.Invoking(() => result.FirstError).Should().ThrowExactly<InvalidOperationException>()
            .WithMessage(UninitializedMessage);
    }

    [Fact]
    public void Default_WhenCallingAnyCombinator_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var result = default(ErrorOr<int>);

        // Act & Assert
        FluentActions.Invoking(() => result.Then(static value => value + 1))
            .Should().ThrowExactly<InvalidOperationException>().WithMessage(UninitializedMessage);
        FluentActions.Invoking(() => result.ThenDo(static _ => { }))
            .Should().ThrowExactly<InvalidOperationException>().WithMessage(UninitializedMessage);
        FluentActions.Invoking(() => result.Else(0))
            .Should().ThrowExactly<InvalidOperationException>().WithMessage(UninitializedMessage);
        FluentActions.Invoking(() => result.ElseDo(static _ => { }))
            .Should().ThrowExactly<InvalidOperationException>().WithMessage(UninitializedMessage);
        FluentActions.Invoking(() => result.Match(static value => value, static errors => errors.Count))
            .Should().ThrowExactly<InvalidOperationException>().WithMessage(UninitializedMessage);
        FluentActions.Invoking(() => result.MatchFirst(static value => value, static _ => 0))
            .Should().ThrowExactly<InvalidOperationException>().WithMessage(UninitializedMessage);
        FluentActions.Invoking(() => result.Switch(static _ => { }, static _ => { }))
            .Should().ThrowExactly<InvalidOperationException>().WithMessage(UninitializedMessage);
        FluentActions.Invoking(() => result.SwitchFirst(static _ => { }, static _ => { }))
            .Should().ThrowExactly<InvalidOperationException>().WithMessage(UninitializedMessage);
        FluentActions.Invoking(() => result.FailIf(static _ => true, Error.Validation()))
            .Should().ThrowExactly<InvalidOperationException>().WithMessage(UninitializedMessage);
    }

    [Fact]
    public async Task Default_WhenCallingAnAsyncCombinator_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var result = default(ErrorOr<int>);

        // Act & Assert
        await FluentActions.Awaiting(() => result.ThenAsync(static value => Task.FromResult(value + 1)))
            .Should().ThrowExactlyAsync<InvalidOperationException>().WithMessage(UninitializedMessage);
        await FluentActions.Awaiting(() => result.ElseAsync(Task.FromResult(0)))
            .Should().ThrowExactlyAsync<InvalidOperationException>().WithMessage(UninitializedMessage);
        await FluentActions.Awaiting(() => result.SwitchAsync(static _ => Task.CompletedTask, static _ => Task.CompletedTask))
            .Should().ThrowExactlyAsync<InvalidOperationException>().WithMessage(UninitializedMessage);
        await FluentActions.Awaiting(() => result.FailIfAsync(static _ => Task.FromResult(true), Error.Validation()))
            .Should().ThrowExactlyAsync<InvalidOperationException>().WithMessage(UninitializedMessage);
    }

    [Fact]
    public void Default_WhenMatchedWithANullArm_ShouldTakeTheNullArm()
    {
        // Arrange
        var result = default(ErrorOr<int>);

        // Act
        var description = result switch
        {
            Success<int> success => $"value {success.Value}",
            Failure failure => $"{failure.Errors.Count} errors",
            null => "no case"
        };

        // Assert
        description.Should().Be("no case");
    }

    [Fact]
    public void Default_WhenCallingToString_ShouldNotThrowAndReturnSentinel()
    {
        // Arrange
        var result = default(ErrorOr<int>);

        // Act
        string? text = null;
        var act = () => text = result.ToString();

        // Assert
        act.Should().NotThrow();
        text.Should().Contain("uninitialized");
    }

    [Fact]
    public void Default_WhenComparedWithEquals_ShouldNotThrowAndTreatDefaultsAsEqual()
    {
        // Arrange
        var first = default(ErrorOr<int>);
        var second = default(ErrorOr<int>);
        ErrorOr<int> success = 42;

        // Act & Assert
        first.Equals(second).Should().BeTrue();
        (first == second).Should().BeTrue();
        first.Equals(success).Should().BeFalse();
        (first != success).Should().BeTrue();
        success.Equals(first).Should().BeFalse();
    }

    [Fact]
    public void Default_WhenGettingHashCode_ShouldNotThrowAndReturnZero()
    {
        // Arrange
        var result = default(ErrorOr<int>);

        // Act
        var act = () => result.GetHashCode();

        // Assert
        act.Should().NotThrow();
        result.GetHashCode().Should().Be(0);
    }

    [Fact]
    public void Default_WhenValueTypeIsNullable_GetHashCodeShouldNotThrow()
    {
        // Arrange
        ErrorOr<string?> errorOrNull = default;

        // Act
        Action act = () => _ = errorOrNull.GetHashCode();

        // Assert
        act.Should().NotThrow();
    }
}
