namespace ErrorOr;

public readonly partial union ErrorOr<TValue>
{
    /// <summary>
    ///     If the state is a value, the provided function <paramref name="onValue" /> is executed and its result is returned.
    /// </summary>
    /// <typeparam name="TNextValue">The type of the result.</typeparam>
    /// <param name="onValue">The function to execute if the state is a value.</param>
    /// <returns>
    ///     The result from calling <paramref name="onValue" /> if state is value; otherwise the original
    ///     <see cref="Failure" />.
    /// </returns>
    public ErrorOr<TNextValue> Then<TNextValue>(Func<TValue, ErrorOr<TNextValue>> onValue)
    {
        ArgumentNullException.ThrowIfNull(onValue);

        return this switch
        {
            Success<TValue> success => onValue(success.Value),
            Failure failure => failure,
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is a value, the provided <paramref name="action" /> is invoked.
    /// </summary>
    /// <param name="action">The action to execute if the state is a value.</param>
    /// <returns>The original <see cref="ErrorOr{TValue}" /> instance.</returns>
    public ErrorOr<TValue> ThenDo(Action<TValue> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        switch (this)
        {
            case Success<TValue> success:
                action(success.Value);
                return this;
            case Failure:
                return this;
            case null:
                break; // see the note in ErrorOr.Switch.cs
        }

        throw Uninitialized();
    }

    /// <summary>
    ///     If the state is a value, the provided function <paramref name="onValue" /> is executed and its result is returned.
    /// </summary>
    /// <typeparam name="TNextValue">The type of the result.</typeparam>
    /// <param name="onValue">The function to execute if the state is a value.</param>
    /// <returns>
    ///     The result from calling <paramref name="onValue" /> if state is value; otherwise the original
    ///     <see cref="Failure" />.
    /// </returns>
    public ErrorOr<TNextValue> Then<TNextValue>(Func<TValue, TNextValue> onValue)
    {
        ArgumentNullException.ThrowIfNull(onValue);

        return this switch
        {
            Success<TValue> success => onValue(success.Value),
            Failure failure => failure,
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is a value, the provided function <paramref name="onValue" /> is executed asynchronously and its
    ///     result is returned.
    /// </summary>
    /// <typeparam name="TNextValue">The type of the result.</typeparam>
    /// <param name="onValue">The function to execute if the state is a value.</param>
    /// <returns>
    ///     The result from calling <paramref name="onValue" /> if state is value; otherwise the original
    ///     <see cref="Failure" />.
    /// </returns>
    public async Task<ErrorOr<TNextValue>> ThenAsync<TNextValue>(Func<TValue, Task<ErrorOr<TNextValue>>> onValue)
    {
        ArgumentNullException.ThrowIfNull(onValue);

        return this switch
        {
            Success<TValue> success => await onValue(success.Value).ConfigureAwait(false),
            Failure failure => failure,
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is a value, the provided <paramref name="action" /> is invoked asynchronously.
    /// </summary>
    /// <param name="action">The action to execute if the state is a value.</param>
    /// <returns>The original <see cref="ErrorOr{TValue}" /> instance.</returns>
    public async Task<ErrorOr<TValue>> ThenDoAsync(Func<TValue, Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        switch (this)
        {
            case Success<TValue> success:
                await action(success.Value).ConfigureAwait(false);
                return this;
            case Failure:
                return this;
            case null:
                break; // see the note in ErrorOr.Switch.cs
        }

        throw Uninitialized();
    }

    /// <summary>
    ///     If the state is a value, the provided function <paramref name="onValue" /> is executed asynchronously and its
    ///     result is returned.
    /// </summary>
    /// <typeparam name="TNextValue">The type of the result.</typeparam>
    /// <param name="onValue">The function to execute if the state is a value.</param>
    /// <returns>
    ///     The result from calling <paramref name="onValue" /> if state is value; otherwise the original
    ///     <see cref="Failure" />.
    /// </returns>
    public async Task<ErrorOr<TNextValue>> ThenAsync<TNextValue>(Func<TValue, Task<TNextValue>> onValue)
    {
        ArgumentNullException.ThrowIfNull(onValue);

        return this switch
        {
            Success<TValue> success => await onValue(success.Value).ConfigureAwait(false),
            Failure failure => failure,
            null => throw Uninitialized()
        };
    }
}
