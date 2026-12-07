namespace ErrorOr;

/// <summary>
///     The outcome of an operation: a <see cref="Success{TValue}" /> that holds the value, or a
///     <see cref="Failure" /> that holds one or more errors.
/// </summary>
/// <remarks>
///     <para>
///         A C# 15 union. Match it with a <c>switch</c> that names both cases:
///         <c>result switch { Success&lt;T&gt; success =&gt; ..., Failure failure =&gt; ... }</c>.
///         The union's <c>Value</c> property is the case it holds; <see cref="SuccessValue" /> is the value
///         inside the success case.
///     </para>
///     <para>
///         <c>default(ErrorOr&lt;TValue&gt;)</c> holds no case and is a bug: every member throws
///         <see cref="InvalidOperationException" /> on it, except <see cref="Equals(ErrorOr{TValue})" />,
///         <see cref="GetHashCode" /> and <see cref="ToString" />, which must not throw.
///     </para>
/// </remarks>
/// <typeparam name="TValue">The type of the value in the success case.</typeparam>
public readonly partial union ErrorOr<TValue>(Success<TValue>, Failure)
{
    /// <summary>
    ///     Gets a value indicating whether the state is success.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown on <c>default(ErrorOr&lt;TValue&gt;)</c>.</exception>
    public bool IsSuccess => this switch
    {
        Success<TValue> => true,
        Failure => false,
        null => throw Uninitialized()
    };

    /// <summary>
    ///     Gets a value indicating whether the state is error.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown on <c>default(ErrorOr&lt;TValue&gt;)</c>.</exception>
    public bool IsError => this switch
    {
        Success<TValue> => false,
        Failure => true,
        null => throw Uninitialized()
    };

    /// <summary>
    ///     Gets the value of the success case.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the state is error, or on <c>default(ErrorOr&lt;TValue&gt;)</c>.
    /// </exception>
    public TValue SuccessValue => this switch
    {
        Success<TValue> success => success.Value,
        Failure => throw new InvalidOperationException(
            "The SuccessValue property cannot be accessed when errors have been recorded. Check IsError before accessing SuccessValue."),
        null => throw Uninitialized()
    };

    /// <summary>
    ///     Gets the errors of the failure case, at least one.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the state is success, or on <c>default(ErrorOr&lt;TValue&gt;)</c>.
    /// </exception>
    public IReadOnlyList<Error> Errors => this switch
    {
        Success<TValue> => throw new InvalidOperationException(
            "The Errors property cannot be accessed when no errors have been recorded. Check IsError before accessing Errors."),
        Failure failure => failure.Errors,
        null => throw Uninitialized()
    };

    /// <summary>
    ///     Gets the errors of the failure case, or an empty list in the success case.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown on <c>default(ErrorOr&lt;TValue&gt;)</c>.</exception>
    public IReadOnlyList<Error> ErrorsOrEmpty => this switch
    {
        Success<TValue> => EmptyErrors.Instance,
        Failure failure => failure.Errors,
        null => throw Uninitialized()
    };

    /// <summary>
    ///     Gets the first error of the failure case.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the state is success, or on <c>default(ErrorOr&lt;TValue&gt;)</c>.
    /// </exception>
    public Error FirstError => this switch
    {
        Success<TValue> => throw new InvalidOperationException(
            "The FirstError property cannot be accessed when no errors have been recorded. Check IsError before accessing FirstError."),
        Failure failure => failure.Errors[0],
        null => throw Uninitialized()
    };

    /// <summary>
    ///     Returns a string representation of the case. Safe to call on <c>default(ErrorOr&lt;TValue&gt;)</c>,
    ///     which returns a sentinel string instead of throwing, so debug-time inspection is possible.
    /// </summary>
    public override string ToString()
    {
        return this switch
        {
            Success<TValue> success => $"ErrorOr {{ IsError = False, Value = {success.Value} }}",
            Failure failure => $"ErrorOr {{ IsError = True, FirstError = {failure.Errors[0]} }}",
            null => $"ErrorOr<{typeof(TValue).Name}> {{ uninitialized — default(ErrorOr<TValue>) }}"
        };
    }

    /// <summary>
    ///     The exception every member except equality and <see cref="ToString" /> throws on
    ///     <c>default(ErrorOr&lt;TValue&gt;)</c>, a value that holds no case.
    /// </summary>
    private static InvalidOperationException Uninitialized()
    {
        return new InvalidOperationException(
            $"Access on default(ErrorOr<{typeof(TValue).Name}>) is invalid. " +
            "An uninitialized ErrorOr<TValue> holds neither a Success nor a Failure. " +
            "Construct via implicit conversion from TValue/Error, from a Success<TValue> or Failure case, or via factory methods. " +
            "Common cause: a field declared without initialization, e.g. `private ErrorOr<int> _result;` — assign before reading.");
    }
}
