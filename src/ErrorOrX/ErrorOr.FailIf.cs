namespace ErrorOr;

public readonly partial union ErrorOr<TValue>
{
    /// <summary>
    ///     If the state is value, the provided function <paramref name="onValue" /> is invoked.
    ///     If <paramref name="onValue" /> returns true, the given <paramref name="error" /> will be returned, and the state
    ///     will be error.
    /// </summary>
    /// <param name="onValue">The function to execute if the state is value.</param>
    /// <param name="error">The <see cref="Error" /> to return if the given <paramref name="onValue" /> function returned true.</param>
    /// <returns>
    ///     The given <paramref name="error" /> if <paramref name="onValue" /> returns true; otherwise, the original
    ///     <see cref="ErrorOr{TValue}" /> instance.
    /// </returns>
    public ErrorOr<TValue> FailIf(Func<TValue, bool> onValue, in Error error)
    {
        ArgumentNullException.ThrowIfNull(onValue);

        return this switch
        {
            Success<TValue> success when onValue(success.Value) => error,
            Success<TValue> or Failure => this,
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is value, the provided function <paramref name="onValue" /> is invoked.
    ///     If <paramref name="onValue" /> returns true, the given <paramref name="errorBuilder" /> function will be executed,
    ///     and the state will be error.
    /// </summary>
    /// <param name="onValue">The function to execute if the state is value.</param>
    /// <param name="errorBuilder">
    ///     The error builder function to execute and return if the given <paramref name="onValue" />
    ///     function returned true.
    /// </param>
    /// <returns>
    ///     The given <paramref name="errorBuilder" /> functions return value if <paramref name="onValue" /> returns true;
    ///     otherwise, the original <see cref="ErrorOr{TValue}" /> instance.
    /// </returns>
    public ErrorOr<TValue> FailIf(Func<TValue, bool> onValue, Func<TValue, Error> errorBuilder)
    {
        ArgumentNullException.ThrowIfNull(onValue);
        ArgumentNullException.ThrowIfNull(errorBuilder);

        return this switch
        {
            Success<TValue> success when onValue(success.Value) => errorBuilder(success.Value),
            Success<TValue> or Failure => this,
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is value, the provided function <paramref name="onValue" /> is invoked.
    ///     If <paramref name="onValue" /> returns true, the given <paramref name="errorBuilder" /> function will be executed
    ///     asynchronously, and the state will be error.
    /// </summary>
    /// <param name="onValue">The function to execute if the state is value.</param>
    /// <param name="errorBuilder">
    ///     The error builder function to execute and return if the given <paramref name="onValue" />
    ///     function returned true.
    /// </param>
    /// <returns>
    ///     The given <paramref name="errorBuilder" /> functions return value if <paramref name="onValue" /> returns true;
    ///     otherwise, the original <see cref="ErrorOr{TValue}" /> instance.
    /// </returns>
    public async Task<ErrorOr<TValue>> FailIfAsync(Func<TValue, bool> onValue, Func<TValue, Task<Error>> errorBuilder)
    {
        ArgumentNullException.ThrowIfNull(onValue);
        ArgumentNullException.ThrowIfNull(errorBuilder);

        return this switch
        {
            Success<TValue> success when onValue(success.Value) => await errorBuilder(success.Value).ConfigureAwait(false),
            Success<TValue> or Failure => this,
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is value, the provided function <paramref name="onValue" /> is invoked asynchronously.
    ///     If <paramref name="onValue" /> returns true, the given <paramref name="errorBuilder" /> function will be executed,
    ///     and the state will be error.
    /// </summary>
    /// <param name="onValue">The function to execute if the state is value.</param>
    /// <param name="errorBuilder">
    ///     The error builder function to execute and return if the given <paramref name="onValue" />
    ///     function returned true.
    /// </param>
    /// <returns>
    ///     The given <paramref name="errorBuilder" /> functions return value if <paramref name="onValue" /> returns true;
    ///     otherwise, the original <see cref="ErrorOr{TValue}" /> instance.
    /// </returns>
    public async Task<ErrorOr<TValue>> FailIfAsync(Func<TValue, Task<bool>> onValue, Func<TValue, Error> errorBuilder)
    {
        ArgumentNullException.ThrowIfNull(onValue);
        ArgumentNullException.ThrowIfNull(errorBuilder);

        return this switch
        {
            Success<TValue> success when await onValue(success.Value).ConfigureAwait(false) => errorBuilder(success.Value),
            Success<TValue> or Failure => this,
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is value, the provided function <paramref name="onValue" /> is invoked asynchronously.
    ///     If <paramref name="onValue" /> returns true, the given <paramref name="error" /> will be returned, and the state
    ///     will be error.
    /// </summary>
    /// <param name="onValue">The function to execute if the statement is value.</param>
    /// <param name="error">The <see cref="Error" /> to return if the given <paramref name="onValue" /> function returned true.</param>
    /// <returns>
    ///     The given <paramref name="error" /> if <paramref name="onValue" /> returns true; otherwise, the original
    ///     <see cref="ErrorOr{TValue}" /> instance.
    /// </returns>
    public async Task<ErrorOr<TValue>> FailIfAsync(Func<TValue, Task<bool>> onValue, Error error)
    {
        ArgumentNullException.ThrowIfNull(onValue);

        return this switch
        {
            Success<TValue> success when await onValue(success.Value).ConfigureAwait(false) => error,
            Success<TValue> or Failure => this,
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is value, the provided function <paramref name="onValue" /> is invoked asynchronously.
    ///     If <paramref name="onValue" /> returns true, the given <paramref name="errorBuilder" /> function will be executed
    ///     asynchronously, and the state will be error.
    /// </summary>
    /// <param name="onValue">The function to execute if the state is value.</param>
    /// <param name="errorBuilder">
    ///     The error builder function to execute and return if the given <paramref name="onValue" />
    ///     function returned true.
    /// </param>
    /// <returns>
    ///     The given <paramref name="errorBuilder" /> functions return value if <paramref name="onValue" /> returns true;
    ///     otherwise, the original <see cref="ErrorOr{TValue}" /> instance.
    /// </returns>
    public async Task<ErrorOr<TValue>> FailIfAsync(Func<TValue, Task<bool>> onValue,
        Func<TValue, Task<Error>> errorBuilder)
    {
        ArgumentNullException.ThrowIfNull(onValue);
        ArgumentNullException.ThrowIfNull(errorBuilder);

        return this switch
        {
            Success<TValue> success when await onValue(success.Value).ConfigureAwait(false) =>
                await errorBuilder(success.Value).ConfigureAwait(false),
            Success<TValue> or Failure => this,
            null => throw Uninitialized()
        };
    }
}
