namespace ErrorOrX.Tests.ErrorOr;

public sealed class ErrorOrEqualityTests
{
    public static readonly TheoryData<SerializableError[], SerializableError[]> DifferentErrors =
        new()
        {
            {
                // Different number of entries
                [
                    Error.Validation("User.Name", "Name is too short")
                ],
                [
                    Error.Validation("User.Name", "Name is too short"),
                    Error.Validation("User.Age", "User is too young")
                ]
            },
            {
                // Different errors
                [
                    Error.Validation("User.Name", "Name is too short")
                ],
                [
                    Error.Validation("User.Age", "User is too young")
                ]
            }
        };

    public static readonly TheoryData<string> Names = ["Amichai", "feO2x"];

    public static readonly TheoryData<string, string> DifferentNames =
        new() { { "Amichai", "feO2x" }, { "Tyrion", "Cersei" } };

    [Fact]
    public void Equals_WhenTwoInstancesHaveTheSameErrorsCollection_ShouldReturnTrue()
    {
        Error[] errors =
        [
            Error.Validation("User.Name", "Name is too short"),
            Error.Validation("User.Age", "User is too young")
        ];
        ErrorOr<Person> errorOrPerson1 = errors;
        ErrorOr<Person> errorOrPerson2 = errors;

        var result = errorOrPerson1.Equals(errorOrPerson2);

        result.Should().BeTrue();
    }

    [Fact]
    public void Equals_WhenTwoInstancesHaveDifferentErrorCollectionsWithSameErrors_ShouldReturnTrue()
    {
        var errors1 = new[]
        {
            Error.Validation("User.Name", "Name is too short"), Error.Validation("User.Age", "User is too young")
        };
        var errors2 = new[]
        {
            Error.Validation("User.Name", "Name is too short"), Error.Validation("User.Age", "User is too young")
        };
        ErrorOr<Person> errorOrPerson1 = errors1;
        ErrorOr<Person> errorOrPerson2 = errors2;

        var result = errorOrPerson1.Equals(errorOrPerson2);

        result.Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(DifferentErrors))]
    public void Equals_WhenTwoInstancesHaveDifferentErrors_ShouldReturnFalse(SerializableError[] errors1,
        SerializableError[] errors2)
    {
        ErrorOr<Person> errorOrPerson1 = errors1.Select(static e => e.Value).ToArray();
        ErrorOr<Person> errorOrPerson2 = errors2.Select(static e => e.Value).ToArray();

        var result = errorOrPerson1.Equals(errorOrPerson2);

        result.Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Equals_WhenTwoInstancesHaveEqualValues_ShouldReturnTrue(string name)
    {
        ErrorOr<Person> errorOrPerson1 = new Person(name);
        ErrorOr<Person> errorOrPerson2 = new Person(name);

        var result = errorOrPerson1.Equals(errorOrPerson2);

        result.Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(DifferentNames))]
    public void Equals_WhenTwoInstancesHaveDifferentValues_ShouldReturnFalse(string name1, string name2)
    {
        ErrorOr<Person> errorOrPerson1 = new Person(name1);
        ErrorOr<Person> errorOrPerson2 = new Person(name2);

        var result = errorOrPerson1.Equals(errorOrPerson2);

        result.Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void GetHashCode_WhenTwoInstancesHaveEqualValues_ShouldReturnSameHashCode(string name)
    {
        ErrorOr<Person> errorOrPerson1 = new Person(name);
        ErrorOr<Person> errorOrPerson2 = new Person(name);

        var hashCode1 = errorOrPerson1.GetHashCode();
        var hashCode2 = errorOrPerson2.GetHashCode();

        hashCode1.Should().Be(hashCode2);
    }

    [Theory]
    [MemberData(nameof(DifferentNames))]
    public void GetHashCode_WhenTwoInstanceHaveDifferentValues_ShouldReturnDifferentHashCodes(
        string name1,
        string name2)
    {
        ErrorOr<Person> errorOrPerson1 = new Person(name1);
        ErrorOr<Person> errorOrPerson2 = new Person(name2);

        var hashCode1 = errorOrPerson1.GetHashCode();
        var hashCode2 = errorOrPerson2.GetHashCode();

        hashCode1.Should().NotBe(hashCode2);
    }

    [Fact]
    public void GetHashCode_WhenTwoInstancesHaveEqualErrors_ShouldReturnSameHashCode()
    {
        var errors1 = new[]
        {
            Error.Validation("User.Name", "Name is too short"), Error.Validation("User.Age", "User is too young")
        };
        var errors2 = new[]
        {
            Error.Validation("User.Name", "Name is too short"), Error.Validation("User.Age", "User is too young")
        };
        ErrorOr<Person> errorOrPerson1 = errors1;
        ErrorOr<Person> errorOrPerson2 = errors2;

        var hashCode1 = errorOrPerson1.GetHashCode();
        var hashCode2 = errorOrPerson2.GetHashCode();

        hashCode1.Should().Be(hashCode2);
    }

    [Theory]
    [MemberData(nameof(DifferentErrors))]
    public void GetHashCode_WhenTwoInstancesHaveDifferentErrors_ShouldReturnDifferentHashCodes(
        SerializableError[] errors1,
        SerializableError[] errors2)
    {
        ErrorOr<Person> errorOrPerson1 = errors1.Select(static e => e.Value).ToArray();
        ErrorOr<Person> errorOrPerson2 = errors2.Select(static e => e.Value).ToArray();

        var hashCode1 = errorOrPerson1.GetHashCode();
        var hashCode2 = errorOrPerson2.GetHashCode();

        hashCode1.Should().NotBe(hashCode2);
    }

    // A C# 15 union declares no equality of its own; ErrorOr<TValue> declares it on the union body
    // (Equals, Equals(object), GetHashCode, == and !=), so these pin the operators and the boxed path too.
    [Fact]
    public void Operators_CompareTheCases()
    {
        ErrorOr<Person> amichai = new Person("Amichai");
        ErrorOr<Person> sameAmichai = new Person("Amichai");
        ErrorOr<Person> notFound = Error.NotFound("Person.NotFound", "No such person");
        ErrorOr<Person> sameNotFound = Error.NotFound("Person.NotFound", "No such person");

        (amichai == sameAmichai).Should().BeTrue();
        (amichai != sameAmichai).Should().BeFalse();
        (notFound == sameNotFound).Should().BeTrue();
        (amichai == notFound).Should().BeFalse();
        (amichai != notFound).Should().BeTrue();
    }

    [Fact]
    public void EqualsObject_WhenBoxed_ComparesTheCases()
    {
        ErrorOr<Person> amichai = new Person("Amichai");
        object boxed = (ErrorOr<Person>)new Person("Amichai");

        amichai.Equals(boxed).Should().BeTrue();
        amichai.Equals((object)new Person("Amichai")).Should().BeFalse();
        amichai.Equals((object?)null).Should().BeFalse();
    }

    [Fact]
    public void Equals_WhenSameValueButDifferentCases_ShouldReturnFalse()
    {
        // ErrorOr<Error[]> can hold an error array as its success value; that success never equals a failure
        // with the same errors, because the two cases stay distinct.
        Error[] errors = [Error.Conflict()];
        ErrorOr<Error[]> success = new Success<Error[]>(errors);
        ErrorOr<Error[]> failure = new Failure(errors);

        success.Equals(failure).Should().BeFalse();
    }

    [Fact]
    public void HashSet_FindsAnEqualErrorOr()
    {
        var set = new HashSet<ErrorOr<Person>> { new Person("Amichai"), Error.Validation("A", "B") };

        set.Should().Contain(new Person("Amichai"));
        set.Should().Contain(Error.Validation("A", "B"));
        set.Should().NotContain(new Person("Cersei"));
    }

    private sealed record Person(string Name);
}
