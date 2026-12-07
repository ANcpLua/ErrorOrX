namespace ErrorOr;

// Switch statements over the union name both cases and null, then `case null: break;` and throw after the
// switch. The shorter form `case null: throw ...;` makes the switch exhaustive with an unreachable end, and the
// SDK 11.0.100 compiler (Roslyn 5.12.0-1.26529.118) then emits a branch past the end of the method in an optimized
// (Release) build: the call fails with InvalidProgramException. That is the compiler issue dotnet/roslyn 85809,
// fixed upstream and expected in SDK 11.0.101. It is not specific to unions (closed hierarchies fail the same way),
// and async methods fail too when runtime async is on; Debug builds and switch expressions are not affected
// (measured 2026-12-07). The workaround can go once the repository builds with SDK 11.0.101.
public readonly partial union ErrorOr<TValue>
{
    /// <summary>
    ///     Executes the appropriate action based on the case of the <see cref="ErrorOr{TValue}" />.
    ///     If the case is <see cref="Failure" />, <paramref name="onError" /> is executed.
    ///     If the case is <see cref="Success{TValue}" />, <paramref name="onValue" /> is executed.
    /// </summary>
    /// <param name="onValue">The action to execute if the state is a value.</param>
    /// <param name="onError">The action to execute if the state is an error.</param>
    public void Switch(Action<TValue> onValue, Action<IReadOnlyList<Error>> onError)
    {
        ArgumentNullException.ThrowIfNull(onValue);
        ArgumentNullException.ThrowIfNull(onError);

        switch (this)
        {
            case Success<TValue> success:
                onValue(success.Value);
                return;
            case Failure failure:
                onError(failure.Errors);
                return;
            case null:
                break; // see the note in ErrorOr.Switch.cs
        }

        throw Uninitialized();
    }

    /// <summary>
    ///     Asynchronously executes the appropriate action based on the case of the <see cref="ErrorOr{TValue}" />.
    /// </summary>
    /// <param name="onValue">The asynchronous action to execute if the state is a value.</param>
    /// <param name="onError">The asynchronous action to execute if the state is an error.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public async Task SwitchAsync(Func<TValue, Task> onValue, Func<IReadOnlyList<Error>, Task> onError)
    {
        ArgumentNullException.ThrowIfNull(onValue);
        ArgumentNullException.ThrowIfNull(onError);

        switch (this)
        {
            case Success<TValue> success:
                await onValue(success.Value).ConfigureAwait(false);
                return;
            case Failure failure:
                await onError(failure.Errors).ConfigureAwait(false);
                return;
            case null:
                break; // see the note in ErrorOr.Switch.cs
        }

        throw Uninitialized();
    }

    /// <summary>
    ///     Executes the appropriate action based on the case of the <see cref="ErrorOr{TValue}" />, passing the first
    ///     error to <paramref name="onFirstError" />.
    /// </summary>
    /// <param name="onValue">The action to execute if the state is a value.</param>
    /// <param name="onFirstError">The action to execute with the first error if the state is an error.</param>
    public void SwitchFirst(Action<TValue> onValue, Action<Error> onFirstError)
    {
        ArgumentNullException.ThrowIfNull(onValue);
        ArgumentNullException.ThrowIfNull(onFirstError);

        switch (this)
        {
            case Success<TValue> success:
                onValue(success.Value);
                return;
            case Failure failure:
                onFirstError(failure.Errors[0]);
                return;
            case null:
                break; // see the note in ErrorOr.Switch.cs
        }

        throw Uninitialized();
    }

    /// <summary>
    ///     Asynchronously executes the appropriate action based on the case of the <see cref="ErrorOr{TValue}" />,
    ///     passing the first error to <paramref name="onFirstError" />.
    /// </summary>
    /// <param name="onValue">The asynchronous action to execute if the state is a value.</param>
    /// <param name="onFirstError">The asynchronous action to execute with the first error if the state is an error.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public async Task SwitchFirstAsync(Func<TValue, Task> onValue, Func<Error, Task> onFirstError)
    {
        ArgumentNullException.ThrowIfNull(onValue);
        ArgumentNullException.ThrowIfNull(onFirstError);

        switch (this)
        {
            case Success<TValue> success:
                await onValue(success.Value).ConfigureAwait(false);
                return;
            case Failure failure:
                await onFirstError(failure.Errors[0]).ConfigureAwait(false);
                return;
            case null:
                break; // see the note in ErrorOr.Switch.cs
        }

        throw Uninitialized();
    }
}
