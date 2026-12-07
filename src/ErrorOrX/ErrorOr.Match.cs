namespace ErrorOr;

public readonly partial union ErrorOr<TValue>
{
    /// <summary>
    ///     Executes the appropriate function based on the case of the <see cref="ErrorOr{TValue}" />.
    ///     If the case is <see cref="Success{TValue}" />, <paramref name="onValue" /> is executed and its result is returned.
    ///     If the case is <see cref="Failure" />, <paramref name="onError" /> is executed and its result is returned.
    /// </summary>
    /// <typeparam name="TNextValue">The type of the result.</typeparam>
    /// <param name="onValue">The function to execute if the state is a value.</param>
    /// <param name="onError">The function to execute if the state is an error.</param>
    /// <returns>The result of the executed function.</returns>
    public TNextValue Match<TNextValue>(Func<TValue, TNextValue> onValue,
        Func<IReadOnlyList<Error>, TNextValue> onError)
    {
        ArgumentNullException.ThrowIfNull(onValue);
        ArgumentNullException.ThrowIfNull(onError);

        return this switch
        {
            Success<TValue> success => onValue(success.Value),
            Failure failure => onError(failure.Errors),
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     Asynchronously executes the appropriate function based on the case of the <see cref="ErrorOr{TValue}" />.
    /// </summary>
    /// <typeparam name="TNextValue">The type of the result.</typeparam>
    /// <param name="onValue">The asynchronous function to execute if the state is a value.</param>
    /// <param name="onError">The asynchronous function to execute if the state is an error.</param>
    /// <returns>A task representing the asynchronous operation that yields the result of the executed function.</returns>
    public Task<TNextValue> MatchAsync<TNextValue>(Func<TValue, Task<TNextValue>> onValue,
        Func<IReadOnlyList<Error>, Task<TNextValue>> onError)
    {
        ArgumentNullException.ThrowIfNull(onValue);
        ArgumentNullException.ThrowIfNull(onError);

        return this switch
        {
            Success<TValue> success => onValue(success.Value),
            Failure failure => onError(failure.Errors),
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     Executes the appropriate function based on the case of the <see cref="ErrorOr{TValue}" />.
    ///     If the case is <see cref="Success{TValue}" />, <paramref name="onValue" /> is executed and its result is returned.
    ///     If the case is <see cref="Failure" />, <paramref name="onFirstError" /> is executed with the first error, and its
    ///     result is returned.
    /// </summary>
    /// <typeparam name="TNextValue">The type of the result.</typeparam>
    /// <param name="onValue">The function to execute if the state is a value.</param>
    /// <param name="onFirstError">The function to execute with the first error if the state is an error.</param>
    /// <returns>The result of the executed function.</returns>
    public TNextValue MatchFirst<TNextValue>(Func<TValue, TNextValue> onValue, Func<Error, TNextValue> onFirstError)
    {
        ArgumentNullException.ThrowIfNull(onValue);
        ArgumentNullException.ThrowIfNull(onFirstError);

        return this switch
        {
            Success<TValue> success => onValue(success.Value),
            Failure failure => onFirstError(failure.Errors[0]),
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     Asynchronously executes the appropriate function based on the case of the <see cref="ErrorOr{TValue}" />,
    ///     passing the first error to <paramref name="onFirstError" />.
    /// </summary>
    /// <typeparam name="TNextValue">The type of the result.</typeparam>
    /// <param name="onValue">The asynchronous function to execute if the state is a value.</param>
    /// <param name="onFirstError">The asynchronous function to execute with the first error if the state is an error.</param>
    /// <returns>A task representing the asynchronous operation that yields the result of the executed function.</returns>
    public Task<TNextValue> MatchFirstAsync<TNextValue>(Func<TValue, Task<TNextValue>> onValue,
        Func<Error, Task<TNextValue>> onFirstError)
    {
        ArgumentNullException.ThrowIfNull(onValue);
        ArgumentNullException.ThrowIfNull(onFirstError);

        return this switch
        {
            Success<TValue> success => onValue(success.Value),
            Failure failure => onFirstError(failure.Errors[0]),
            null => throw Uninitialized()
        };
    }
}
