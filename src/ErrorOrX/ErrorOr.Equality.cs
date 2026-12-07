namespace ErrorOr;

/// <summary>
///     A union adds no equality, so <see cref="ErrorOr{TValue}" /> declares it: two instances are equal when
///     they hold equal cases. Success cases compare their values with <see cref="EqualityComparer{T}.Default" />;
///     failure cases compare their errors in order.
/// </summary>
public readonly partial union ErrorOr<TValue> : IEquatable<ErrorOr<TValue>>
{
    /// <inheritdoc />
    /// <remarks>
    ///     Tolerates <c>default(ErrorOr&lt;TValue&gt;)</c> on either side: two default instances are equal,
    ///     default and a case are not. Equals and GetHashCode must not throw, because dictionaries and sets
    ///     call them on whatever key they are given.
    /// </remarks>
    public bool Equals(ErrorOr<TValue> other)
    {
        return Equals(Value, other.Value);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is ErrorOr<TValue> other && Equals(other);
    }

    /// <inheritdoc />
    /// <remarks>
    ///     Returns 0 for <c>default(ErrorOr&lt;TValue&gt;)</c> instead of throwing.
    /// </remarks>
    public override int GetHashCode()
    {
        return Value?.GetHashCode() ?? 0;
    }

    /// <summary>Returns whether <paramref name="left" /> and <paramref name="right" /> hold equal cases.</summary>
    public static bool operator ==(ErrorOr<TValue> left, ErrorOr<TValue> right)
    {
        return left.Equals(right);
    }

    /// <summary>Returns whether <paramref name="left" /> and <paramref name="right" /> hold different cases.</summary>
    public static bool operator !=(ErrorOr<TValue> left, ErrorOr<TValue> right)
    {
        return !left.Equals(right);
    }
}
