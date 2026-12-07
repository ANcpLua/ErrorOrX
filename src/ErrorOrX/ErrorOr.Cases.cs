using System.Collections.Immutable;

namespace ErrorOr;

/// <summary>
///     The success case of <see cref="ErrorOr{TValue}" />: the operation produced <see cref="Value" />.
/// </summary>
/// <typeparam name="TValue">The type of the value.</typeparam>
public sealed record Success<TValue>
{
    /// <summary>
    ///     Creates the success case for <paramref name="value" />.
    /// </summary>
    /// <param name="value">The value. It must not be null.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value" /> is null.</exception>
    public Success(TValue value)
    {
        if (value is null) throw new ArgumentNullException(nameof(value));
        Value = value;
    }

    /// <summary>
    ///     Gets the value the operation produced. Never null.
    /// </summary>
    public TValue Value { get; }

    /// <summary>
    ///     Deconstructs the case for positional patterns such as <c>Success&lt;int&gt;(var value)</c>.
    /// </summary>
    /// <param name="value">The value.</param>
    public void Deconstruct(out TValue value)
    {
        value = Value;
    }
}

/// <summary>
///     The failure case of <see cref="ErrorOr{TValue}" />: the operation failed with one or more <see cref="Errors" />.
/// </summary>
/// <remarks>
///     The case is not generic, so a failure of any <c>ErrorOr&lt;TValue&gt;</c> matches the same
///     <c>Failure</c> pattern. Two failures are equal when they hold equal errors in the same order.
/// </remarks>
public sealed record Failure
{
    /// <summary>
    ///     Creates the failure case for a single <paramref name="error" />.
    /// </summary>
    /// <param name="error">The error.</param>
    public Failure(Error error)
    {
        Errors = ImmutableArray.Create(error);
    }

    /// <summary>
    ///     Creates the failure case for <paramref name="errors" />, copied in their order.
    /// </summary>
    /// <param name="errors">The errors. At least one is required.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="errors" /> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="errors" /> is empty.</exception>
    public Failure(IReadOnlyList<Error> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);

        if (errors.Count is 0)
        {
            throw new ArgumentException(
                "Cannot create an ErrorOr<TValue> from an empty collection of errors. Provide at least one error.",
                nameof(errors));
        }

        Errors = ImmutableArray.CreateRange(errors);
    }

    /// <summary>
    ///     Gets the errors, at least one, in the order they were recorded.
    /// </summary>
    public IReadOnlyList<Error> Errors { get; }

    /// <summary>
    ///     Deconstructs the case for positional patterns such as <c>Failure(var errors)</c>.
    /// </summary>
    /// <param name="errors">The errors.</param>
    public void Deconstruct(out IReadOnlyList<Error> errors)
    {
        errors = Errors;
    }

    /// <summary>
    ///     Returns whether <paramref name="other" /> holds equal errors in the same order.
    /// </summary>
    /// <param name="other">The failure to compare with.</param>
    public bool Equals(Failure? other)
    {
        return other is not null && Errors.SequenceEqual(other.Errors);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hashCode = new HashCode();
        foreach (var error in Errors) hashCode.Add(error);

        return hashCode.ToHashCode();
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return new StringBuilder("Failure { Errors = [").AppendJoin(", ", Errors).Append("] }").ToString();
    }
}
