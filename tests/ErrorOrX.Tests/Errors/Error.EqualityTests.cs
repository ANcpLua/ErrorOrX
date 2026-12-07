namespace ErrorOrX.Tests.Errors;

public sealed class ErrorEqualityTests
{
    public static readonly TheoryData<string, string, int, SerializableMetadata> ValidData =
        new()
        {
            { "CodeA", "DescriptionA", 1, new SerializableMetadata(metadata: null) },
            { "CodeB", "DescriptionB", 3215, new Dictionary<string, object> { { "foo", "bar" }, { "baz", "qux" } } }
        };

    public static readonly TheoryData<SerializableError, SerializableError> DifferentInstances =
        new()
        {
            { Error.Failure(), Error.Forbidden() },
            { Error.NotFound(), Error.NotFound(metadata: new Dictionary<string, object> { ["Foo"] = "Bar" }) },
            { Error.Unexpected(metadata: new Dictionary<string, object> { ["baz"] = "qux" }), Error.Unexpected() },
            {
                Error.Failure(metadata: new Dictionary<string, object> { ["baz"] = "qux" }),
                Error.Failure(metadata: new Dictionary<string, object> { ["Foo"] = "Bar", ["baz"] = "qux" })
            },
            {
                Error.Failure(metadata: new Dictionary<string, object> { ["baz"] = "qux" }),
                Error.Failure(metadata: new Dictionary<string, object> { ["baz"] = "gorge" })
            }
        };

    [Theory]
    [MemberData(nameof(ValidData))]
    public void Equals_WhenTwoInstancesHaveTheSameValues_ShouldReturnTrue(
        string code,
        string description,
        int numericType,
        SerializableMetadata metadata)
    {
        Dictionary<string, object>? dict = metadata;
        var error1 = Error.Custom(numericType, code, description, dict);
        var clonedDictionary = dict is null ? null : new Dictionary<string, object>(dict);
        var error2 = Error.Custom(numericType, code, description, clonedDictionary);

        var result = error1.Equals(error2);

        result.Should().BeTrue();
    }

    [Fact]
    public void Equals_WhenTwoInstancesHaveTheSameMetadataInstanceAndPropertyValues_ShouldReturnTrue()
    {
        var metadata = new Dictionary<string, object> { { "foo", "bar" } };
        var error1 = Error.Custom(1, "Code", "Description", metadata);
        var error2 = Error.Custom(1, "Code", "Description", metadata);

        var result = error1.Equals(error2);

        result.Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(DifferentInstances))]
    public void Equals_WhenTwoInstancesHaveDifferentValues_ShouldReturnFalse(SerializableError error1,
        SerializableError error2)
    {
        var result = ((Error)error1).Equals(error2);

        result.Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(ValidData))]
    public void GetHashCode_WhenTwoInstancesHaveSameValues_ShouldReturnSameHashCode(
        string code,
        string description,
        int numericType,
        SerializableMetadata metadata)
    {
        Dictionary<string, object>? dict = metadata;
        var error1 = Error.Custom(numericType, code, description, dict);
        var clonedDictionary = dict is null ? null : new Dictionary<string, object>(dict);
        var error2 = Error.Custom(numericType, code, description, clonedDictionary);

        var hashCode1 = error1.GetHashCode();
        var hashCode2 = error2.GetHashCode();

        hashCode1.Should().Be(hashCode2);
    }

    [Theory]
    [MemberData(nameof(DifferentInstances))]
    public void GetHashCode_WhenTwoInstancesHaveDifferentValues_ShouldReturnDifferentHashCodes(
        SerializableError error1,
        SerializableError error2)
    {
        var hashCode1 = ((Error)error1).GetHashCode();
        var hashCode2 = ((Error)error2).GetHashCode();

        hashCode1.Should().NotBe(hashCode2);
    }

    // Until 6.0.0 metadata was a FrozenDictionary that enumerated in insertion order, and GetHashCode hashed
    // the entries in that order: two equal errors whose metadata was added in a different order hashed
    // differently (measured 2026-12-07: Equals=True, hashes 1764327225 and 657074707), so HashSet<Error> and
    // dictionary lookups missed equal keys. ANcpLua.Fprog.Analyzers reported the enumeration order (FP0102)
    // when Error became a functional-core type; metadata is now held in key order.
    [Fact]
    public void GetHashCode_WhenEqualMetadataWasAddedInADifferentOrder_ShouldReturnSameHashCode()
    {
        var first = Error.Validation("Code", "Description",
            new Dictionary<string, object> { ["alpha"] = 1, ["beta"] = 2 });
        var second = Error.Validation("Code", "Description",
            new Dictionary<string, object> { ["beta"] = 2, ["alpha"] = 1 });

        first.Should().Be(second);
        first.GetHashCode().Should().Be(second.GetHashCode());
        new HashSet<Error> { first }.Should().Contain(second);
    }

    [Fact]
    public void Metadata_EnumeratesInOrdinalKeyOrder()
    {
        var error = Error.Conflict("Code", "Description",
            new Dictionary<string, object> { ["b"] = 2, ["B"] = 3, ["a"] = 1 });

        error.Metadata!.Keys.Should().Equal("B", "a", "b");
    }
}
