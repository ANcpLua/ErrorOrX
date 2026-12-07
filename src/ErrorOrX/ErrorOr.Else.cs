namespace ErrorOr;

public readonly partial union ErrorOr<TValue>
{
    /// <summary>
    ///     If the state is error, the provided function <paramref name="onError" /> is executed and its result is returned.
    /// </summary>
    /// <param name="onError">The function to execute if the state is error.</param>
    /// <returns>
    ///     The result from calling <paramref name="onError" /> if state is error; otherwise the original
    ///     <see cref="Success{TValue}" />.
    /// </returns>
    public ErrorOr<TValue> Else(Func<IReadOnlyList<Error>, Error> onError)
    {
        ArgumentNullException.ThrowIfNull(onError);

        return this switch
        {
            Success<TValue> => this,
            Failure failure => onError(failure.Errors),
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is error, the provided function <paramref name="onError" /> is executed and its result is returned.
    /// </summary>
    /// <param name="onError">The function to execute if the state is error.</param>
    /// <returns>
    ///     The result from calling <paramref name="onError" /> if state is error; otherwise the original
    ///     <see cref="Success{TValue}" />.
    /// </returns>
    public ErrorOr<TValue> Else(Func<IReadOnlyList<Error>, IReadOnlyList<Error>> onError)
    {
        ArgumentNullException.ThrowIfNull(onError);

        return this switch
        {
            Success<TValue> => this,
            Failure failure => new Failure(onError(failure.Errors)),
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is error, the provided <paramref name="error" /> is returned.
    /// </summary>
    /// <param name="error">The error to return.</param>
    /// <returns>The given <paramref name="error" />.</returns>
    public ErrorOr<TValue> Else(in Error error)
    {
        return this switch
        {
            Success<TValue> => this,
            Failure => error,
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is error, the provided function <paramref name="onError" /> is executed and its result is returned.
    /// </summary>
    /// <param name="onError">The function to execute if the state is error.</param>
    /// <returns>
    ///     The result from calling <paramref name="onError" /> if state is error; otherwise the original
    ///     <see cref="Success{TValue}" />.
    /// </returns>
    public ErrorOr<TValue> Else(Func<IReadOnlyList<Error>, TValue> onError)
    {
        ArgumentNullException.ThrowIfNull(onError);

        return this switch
        {
            Success<TValue> => this,
            Failure failure => onError(failure.Errors),
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is error, the provided value <paramref name="onError" /> is returned.
    /// </summary>
    /// <param name="onError">The value to return if the state is error.</param>
    /// <returns>
    ///     <paramref name="onError" /> if state is error; otherwise the original <see cref="Success{TValue}" />.
    /// </returns>
    public ErrorOr<TValue> Else(TValue onError)
    {
        return this switch
        {
            Success<TValue> => this,
            Failure => onError,
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is error, the provided function <paramref name="onError" /> is executed asynchronously and its result
    ///     is returned.
    /// </summary>
    /// <param name="onError">The function to execute if the state is error.</param>
    /// <returns>
    ///     The result from calling <paramref name="onError" /> if state is error; otherwise the original
    ///     <see cref="Success{TValue}" />.
    /// </returns>
    public async Task<ErrorOr<TValue>> ElseAsync(Func<IReadOnlyList<Error>, Task<TValue>> onError)
    {
        ArgumentNullException.ThrowIfNull(onError);

        return this switch
        {
            Success<TValue> => this,
            Failure failure => await onError(failure.Errors).ConfigureAwait(false),
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is error, the provided function <paramref name="onError" /> is executed asynchronously and its result
    ///     is returned.
    /// </summary>
    /// <param name="onError">The function to execute if the state is error.</param>
    /// <returns>
    ///     The result from calling <paramref name="onError" /> if state is error; otherwise the original
    ///     <see cref="Success{TValue}" />.
    /// </returns>
    public async Task<ErrorOr<TValue>> ElseAsync(Func<IReadOnlyList<Error>, Task<Error>> onError)
    {
        ArgumentNullException.ThrowIfNull(onError);

        return this switch
        {
            Success<TValue> => this,
            Failure failure => await onError(failure.Errors).ConfigureAwait(false),
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is error, the provided function <paramref name="onError" /> is executed asynchronously and its result
    ///     is returned.
    /// </summary>
    /// <param name="onError">The function to execute if the state is error.</param>
    /// <returns>
    ///     The result from calling <paramref name="onError" /> if state is error; otherwise the original
    ///     <see cref="Success{TValue}" />.
    /// </returns>
    public async Task<ErrorOr<TValue>> ElseAsync(Func<IReadOnlyList<Error>, Task<IReadOnlyList<Error>>> onError)
    {
        ArgumentNullException.ThrowIfNull(onError);

        return this switch
        {
            Success<TValue> => this,
            Failure failure => new Failure(await onError(failure.Errors).ConfigureAwait(false)),
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is error, the provided <paramref name="error" /> is awaited and returned.
    /// </summary>
    /// <param name="error">The error to return if the state is error.</param>
    /// <returns>The result from awaiting the given <paramref name="error" />.</returns>
    public async Task<ErrorOr<TValue>> ElseAsync(Task<Error> error)
    {
        return this switch
        {
            Success<TValue> => this,
            Failure => await error.ConfigureAwait(false),
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is error, the provided <paramref name="onError" /> is awaited and its value returned.
    /// </summary>
    /// <param name="onError">The value to await if the state is error.</param>
    /// <returns>
    ///     The awaited <paramref name="onError" /> if state is error; otherwise the original <see cref="Success{TValue}" />.
    /// </returns>
    public async Task<ErrorOr<TValue>> ElseAsync(Task<TValue> onError)
    {
        return this switch
        {
            Success<TValue> => this,
            Failure => await onError.ConfigureAwait(false),
            null => throw Uninitialized()
        };
    }

    /// <summary>
    ///     If the state is error, the provided action <paramref name="onError" /> is executed for side-effects.
    /// </summary>
    /// <param name="onError">The action to execute if the state is error.</param>
    /// <returns>The original <see cref="ErrorOr{TValue}" /> instance.</returns>
    public ErrorOr<TValue> ElseDo(Action<IReadOnlyList<Error>> onError)
    {
        ArgumentNullException.ThrowIfNull(onError);

        switch (this)
        {
            case Success<TValue>:
                return this;
            case Failure failure:
                onError(failure.Errors);
                return this;
            case null:
                break; // see the note in ErrorOr.Switch.cs
        }

        throw Uninitialized();
    }

    /// <summary>
    ///     If the state is error, the provided action <paramref name="onError" /> is executed asynchronously for side-effects.
    /// </summary>
    /// <param name="onError">The action to execute if the state is error.</param>
    /// <returns>The original <see cref="ErrorOr{TValue}" /> instance.</returns>
    public async Task<ErrorOr<TValue>> ElseDoAsync(Func<IReadOnlyList<Error>, Task> onError)
    {
        ArgumentNullException.ThrowIfNull(onError);

        switch (this)
        {
            case Success<TValue>:
                return this;
            case Failure failure:
                await onError(failure.Errors).ConfigureAwait(false);
                return this;
            case null:
                break; // see the note in ErrorOr.Switch.cs
        }

        throw Uninitialized();
    }
}
