using System.Runtime.CompilerServices;

namespace ErrorOrX.Tests.ErrorOr;

/// <summary>
///     ErrorOr&lt;TValue&gt; is a C# 15 union, so it implements <see cref="IUnion" />, whose <c>Value</c> is the case
///     it holds. Until 6.0.0 the type-less view was <c>IErrorOr</c>; 7.0.0 removes it because <see cref="IUnion" />
///     and the non-generic <see cref="Failure" /> case give the same view of any <c>ErrorOr&lt;TValue&gt;</c>. These
///     tests keep the scenarios of the former <c>IErrorOr</c> tests and run them through that view.
/// </summary>
public class ErrorOrInterfaceTests
{
    private sealed record TestPerson(string Name, int Age);

    private static IReadOnlyList<Error>? ErrorsOf(IUnion union)
    {
        return union.Value switch
        {
            Failure failure => failure.Errors,
            _ => null
        };
    }

    #region IUnion - Success State

    [Fact]
    public void UnionValue_WhenNoError_ShouldBeTheSuccessCase()
    {
        // Arrange
        ErrorOr<int> errorOr = 5;

        // Act
        var value = ((IUnion)errorOr).Value;

        // Assert
        value.Should().Be(new Success<int>(5));
        ErrorsOf(errorOr).Should().BeNull();
    }

    [Fact]
    public void SuccessValue_WhenNoError_ShouldReturnValue()
    {
        // Arrange
        ErrorOr<int> errorOr = 5;

        // Act
        var value = errorOr.SuccessValue;

        // Assert
        value.Should().Be(5);
    }

    [Fact]
    public void IsError_WhenNoError_ShouldReturnFalse()
    {
        // Arrange
        ErrorOr<string> errorOr = "success";

        // Act
        var isError = errorOr.IsError;

        // Assert
        isError.Should().BeFalse();
    }

    #endregion

    #region IUnion - Error State

    [Fact]
    public void UnionValue_WhenIsError_ShouldBeTheFailureCaseWithTheError()
    {
        // Arrange
        var error = Error.Validation("Test.Error", "Test error description");
        ErrorOr<int> errorOr = error;

        // Act
        var errors = ErrorsOf(errorOr);

        // Assert
        errors.Should().NotBeNull();
        errors.Should().ContainSingle().Which.Should().Be(error);
    }

    [Fact]
    public void UnionValue_WhenIsErrorWithMultipleErrors_ShouldHoldAllErrors()
    {
        // Arrange
        Error[] expectedErrors =
        [
            Error.Validation("Error.One", "First error"),
            Error.NotFound("Error.Two", "Second error"),
            Error.Conflict("Error.Three", "Third error")
        ];
        ErrorOr<int> errorOr = expectedErrors;

        // Act
        var errors = ErrorsOf(errorOr);

        // Assert
        errors.Should().NotBeNull();
        errors.Should().HaveCount(3);
        errors.Should().Equal(expectedErrors);
    }

    [Fact]
    public void SuccessValue_WhenIsError_ShouldThrowInvalidOperationException()
    {
        // Arrange
        ErrorOr<int> errorOr = Error.Failure();

        // Act
        var act = () => errorOr.SuccessValue;

        // Assert
        act.Should().ThrowExactly<InvalidOperationException>()
            .WithMessage(
                "The SuccessValue property cannot be accessed when errors have been recorded. Check IsError before accessing SuccessValue.");
    }

    [Fact]
    public void IsError_WhenIsError_ShouldReturnTrue()
    {
        // Arrange
        ErrorOr<string> errorOr = Error.NotFound();

        // Act
        var isError = errorOr.IsError;

        // Assert
        isError.Should().BeTrue();
    }

    #endregion

    #region Interface Polymorphism Tests

    [Fact]
    public void ErrorOr_ShouldImplementIUnionAndIEquatable()
    {
        // Arrange
        ErrorOr<int> errorOr = 42;

        // Assert
        errorOr.Should().BeAssignableTo<IUnion>();
        errorOr.Should().BeAssignableTo<IEquatable<ErrorOr<int>>>();
    }

    [Fact]
    public void IUnion_WhenUsedPolymorphically_ShouldWorkCorrectly()
    {
        // Arrange
        ErrorOr<int> intErrorOr = 5;
        ErrorOr<string> stringErrorOr = Error.Validation();
        List<IUnion> unions = [intErrorOr, stringErrorOr];

        // Act & Assert
        ErrorsOf(unions[0]).Should().BeNull();
        unions[0].Value.Should().Be(new Success<int>(5));

        ErrorsOf(unions[1]).Should().ContainSingle();
    }

    [Fact]
    public void SuccessValue_WhenValueIsARecord_ShouldPreserveValue()
    {
        // Arrange
        var expectedPerson = new TestPerson("John", 30);
        ErrorOr<TestPerson> errorOr = expectedPerson;

        // Act
        var actualPerson = errorOr.SuccessValue;

        // Assert
        actualPerson.Should().Be(expectedPerson);
    }

    [Fact]
    public void IUnion_WhenCastFromDifferentErrorOrTypes_ShouldMaintainErrorState()
    {
        // Arrange
        var sharedError = Error.Unauthorized("Auth.Failed", "Authentication failed");
        ErrorOr<int> intErrorOr = sharedError;
        ErrorOr<string> stringErrorOr = sharedError;

        // Assert
        intErrorOr.IsError.Should().BeTrue();
        stringErrorOr.IsError.Should().BeTrue();
        ErrorsOf(intErrorOr)![0].Should().Be(sharedError);
        ErrorsOf(stringErrorOr)![0].Should().Be(sharedError);
        ((IUnion)intErrorOr).Value.Should().Be(((IUnion)stringErrorOr).Value);
    }

    #endregion

    #region Edge Cases

    [Fact]
    public void SuccessValue_WhenValueIsReferenceType_ShouldReturnSameReference()
    {
        // Arrange
        var list = new List<int> { 1, 2, 3 };
        ErrorOr<List<int>> errorOr = list;

        // Act
        var result = errorOr.SuccessValue;

        // Assert
        result.Should().BeSameAs(list);
    }

    [Fact]
    public void UnionErrors_WhenAccessedMultipleTimes_ShouldReturnTheSameList()
    {
        // Arrange
        var error = Error.Conflict();
        ErrorOr<int> errorOr = error;

        // Act
        var errors1 = ErrorsOf(errorOr);
        var errors2 = ErrorsOf(errorOr);

        // Assert - the Failure case holds one immutable list, so every read returns it
        errors1.Should().BeSameAs(errors2);
        errors1.Should().ContainSingle().Which.Should().Be(error);
    }

    [Fact]
    public void IsError_WhenUsedWithResultTypes_ShouldWorkCorrectly()
    {
        // Arrange
        ErrorOr<Success> successResult = Result.Success;
        ErrorOr<Created> createdResult = Result.Created;
        ErrorOr<Deleted> deletedError = Error.NotFound();
        ErrorOr<Updated> updatedError = Error.Conflict();

        // Act & Assert
        successResult.IsError.Should().BeFalse();
        createdResult.IsError.Should().BeFalse();
        deletedError.IsError.Should().BeTrue();
        updatedError.IsError.Should().BeTrue();
    }

    #endregion
}
