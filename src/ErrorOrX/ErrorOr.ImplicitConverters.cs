namespace ErrorOr;

public readonly partial union ErrorOr<TValue>
{
    /// <summary>
    ///     Creates the success case for <paramref name="value" />.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value" /> is null.</exception>
    public static implicit operator ErrorOr<TValue>(TValue value)
    {
        return new Success<TValue>(value);
    }

    /// <summary>
    ///     Creates the failure case for <paramref name="error" />.
    /// </summary>
    public static implicit operator ErrorOr<TValue>(Error error)
    {
        return new Failure(error);
    }

    /// <summary>
    ///     Creates the failure case for <paramref name="errors" />.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="errors" /> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="errors" /> is an empty array.</exception>
    public static implicit operator ErrorOr<TValue>(Error[] errors)
    {
        return new Failure(Guard.NotNull(errors));
    }
}
