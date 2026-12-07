using System.Runtime.CompilerServices;

namespace ErrorOrX.Tests.ErrorOr;

/// <summary>
///     ErrorOr&lt;TValue&gt; as the C# 15 union <c>ErrorOr&lt;TValue&gt;(Success&lt;TValue&gt;, Failure)</c>: which case each
///     conversion creates, matching over the cases, and the contract of the two case records.
/// </summary>
public class ErrorOrUnionTests
{
    private static readonly Error s_notFound = Error.NotFound("Item.NotFound", "Item not found");
    private static readonly Error s_conflict = Error.Conflict("Item.Conflict", "Item conflict");

    private static string Describe(ErrorOr<int> result)
    {
        return result switch
        {
            Success<int> success => $"value {success.Value}",
            Failure failure => $"{failure.Errors.Count} errors, first {failure.Errors[0].Code}",
            null => throw new InvalidOperationException("Uninitialized ErrorOr<int> in test.")
        };
    }

    #region Conversions create the cases

    [Fact]
    public void ImplicitConversion_FromValue_CreatesTheSuccessCase()
    {
        // Act
        ErrorOr<int> result = 5;

        // Assert
        ((IUnion)result).Value.Should().Be(new Success<int>(5));
        Describe(result).Should().Be("value 5");
    }

    [Fact]
    public void ImplicitConversion_FromError_CreatesTheFailureCaseWithOneError()
    {
        // Act
        ErrorOr<int> result = s_notFound;

        // Assert
        ((IUnion)result).Value.Should().Be(new Failure(s_notFound));
        Describe(result).Should().Be("1 errors, first Item.NotFound");
    }

    [Fact]
    public void ImplicitConversion_FromErrorArray_CreatesTheFailureCaseWithErrorsInOrder()
    {
        // Act
        ErrorOr<int> result = new[] { s_conflict, s_notFound };

        // Assert
        ((IUnion)result).Value.Should().Be(new Failure([s_conflict, s_notFound]));
        Describe(result).Should().Be("2 errors, first Item.Conflict");
    }

    [Fact]
    public void UnionConversion_FromCases_CreatesTheSameCases()
    {
        // Act
        ErrorOr<int> success = new Success<int>(7);
        ErrorOr<int> failure = new Failure(s_notFound);

        // Assert
        success.Should().Be((ErrorOr<int>)7);
        failure.Should().Be((ErrorOr<int>)s_notFound);
    }

    [Fact]
    public void FactoryAndToErrorOr_CreateTheSameCasesAsTheConversions()
    {
        // Act & Assert
        ErrorOrFactory.From(3).Should().Be((ErrorOr<int>)3);
        ErrorOrFactory.From<int>(s_notFound).Should().Be((ErrorOr<int>)s_notFound);
        ErrorOrFactory.From<int>([s_notFound, s_conflict]).Should().Be((ErrorOr<int>)new[] { s_notFound, s_conflict });
        new List<Error> { s_notFound }.ToErrorOr<int>().Should().Be((ErrorOr<int>)s_notFound);
    }

    #endregion

    #region Matching

    [Fact]
    public void Switch_PositionalPatterns_DeconstructBothCases()
    {
        // Arrange
        ErrorOr<int> success = 4;
        ErrorOr<int> failure = new[] { s_notFound, s_conflict };

        // Act
        static int Score(ErrorOr<int> result)
        {
            return result switch
            {
                Success<int>(var value) => value,
                Failure(var errors) => -errors.Count,
                null => throw new InvalidOperationException("Uninitialized ErrorOr<int> in test.")
            };
        }

        // Assert
        Score(success).Should().Be(4);
        Score(failure).Should().Be(-2);
    }

    [Fact]
    public void Failure_IsNotGeneric_SoItPassesBetweenErrorOrTypes()
    {
        // Arrange
        ErrorOr<int> parsed = s_notFound;

        // Act - a failure of ErrorOr<int> is returned unchanged as ErrorOr<string>
        ErrorOr<string> rendered = parsed switch
        {
            Success<int> success => success.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Failure failure => failure,
            null => throw new InvalidOperationException("Uninitialized ErrorOr<int> in test.")
        };

        // Assert
        rendered.IsError.Should().BeTrue();
        ((IUnion)rendered).Value.Should().BeSameAs(((IUnion)parsed).Value);
    }

    [Fact]
    public void SuccessOfAnErrorArray_StaysTheSuccessCase()
    {
        // Arrange - the value happens to be an error list; the distinct cases keep it a success
        Error[] payload = [s_notFound];

        // Act
        ErrorOr<Error[]> result = new Success<Error[]>(payload);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.SuccessValue.Should().BeSameAs(payload);
    }

    [Fact]
    public void BoxedErrorOr_IsInspectedThroughIUnion()
    {
        // Arrange
        object boxedSuccess = (ErrorOr<string>)"ok";
        object boxedFailure = (ErrorOr<Guid>)s_conflict;

        // Act
        static string Inspect(object boxed)
        {
            return boxed is IUnion union
                ? union.Value switch
                {
                    Failure failure => failure.Errors[0].Code,
                    { } value => value.GetType().Name,
                    null => "empty"
                }
                : "not a union";
        }

        // Assert
        Inspect(boxedSuccess).Should().Be("Success`1");
        Inspect(boxedFailure).Should().Be("Item.Conflict");
    }

    #endregion

    #region The cases

    [Fact]
    public void Success_WhenValueIsNull_ShouldThrowArgumentNullException()
    {
        // Act
        var act = static () => new Success<string?>(null);

        // Assert
        act.Should().ThrowExactly<ArgumentNullException>().And.ParamName.Should().Be("value");
    }

    [Fact]
    public void Failure_WhenErrorsIsEmpty_ShouldThrowArgumentException()
    {
        // Act
        var act = static () => new Failure([]);

        // Assert
        act.Should().ThrowExactly<ArgumentException>().And.ParamName.Should().Be("errors");
    }

    [Fact]
    public void Failure_WhenErrorsIsNull_ShouldThrowArgumentNullException()
    {
        // Act
        var act = static () => new Failure(default(IReadOnlyList<Error>)!);

        // Assert
        act.Should().ThrowExactly<ArgumentNullException>().And.ParamName.Should().Be("errors");
    }

    [Fact]
    public void Failure_CopiesTheErrors_SoLaterChangesToTheSourceDoNotReachIt()
    {
        // Arrange
        var source = new List<Error> { s_notFound };

        // Act
        var failure = new Failure(source);
        source.Add(s_conflict);

        // Assert
        failure.Errors.Should().Equal(s_notFound);
    }

    [Fact]
    public void Failure_Equality_ComparesErrorsInOrder()
    {
        // Arrange
        var first = new Failure([s_notFound, s_conflict]);
        var same = new Failure([s_notFound, s_conflict]);
        var reordered = new Failure([s_conflict, s_notFound]);

        // Assert
        first.Should().Be(same);
        first.GetHashCode().Should().Be(same.GetHashCode());
        first.Should().NotBe(reordered);
    }

    [Fact]
    public void Cases_ToString_NameTheirContents()
    {
        // Assert
        new Success<int>(3).ToString().Should().Be("Success { Value = 3 }");
        new Failure(s_notFound).ToString().Should().StartWith("Failure { Errors = [").And.Contain("Item.NotFound");
    }

    #endregion
}
