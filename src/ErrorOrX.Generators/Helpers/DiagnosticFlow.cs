using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace ErrorOr.Generators;

/// <summary>
///     Cache-safe source location snapshot for incremental generator models.
/// </summary>
internal readonly record struct LocationInfo(string Path, TextSpan Span, LinePositionSpan LineSpan)
{
    public static LocationInfo From(Location location)
    {
        var mapped = location.GetMappedLineSpan();
        var path = string.IsNullOrEmpty(mapped.Path)
            ? location.SourceTree?.FilePath ?? string.Empty
            : mapped.Path;
        return new LocationInfo(path, location.SourceSpan, mapped.Span);
    }

    public Location ToLocation() => Location.Create(Path, Span, LineSpan);
}

/// <summary>
///     Equatable wrapper for diagnostic format arguments.
/// </summary>
internal readonly record struct EquatableMessageArgs(ImmutableArray<object?> Args)
{
    public static readonly EquatableMessageArgs Empty = new(ImmutableArray<object?>.Empty);

    public bool IsEmpty => Args.IsDefaultOrEmpty;

    public bool Equals(EquatableMessageArgs other)
    {
        var thisEmpty = Args.IsDefaultOrEmpty;
        var otherEmpty = other.Args.IsDefaultOrEmpty;

        if (thisEmpty && otherEmpty) return true;
        if (thisEmpty || otherEmpty || Args.Length != other.Args.Length) return false;

        for (var i = 0; i < Args.Length; i++)
        {
            if (!Equals(Args[i], other.Args[i]))
                return false;
        }

        return true;
    }

    public override int GetHashCode()
    {
        if (Args.IsDefaultOrEmpty)
            return 0;

        unchecked
        {
            var hash = 17;
            foreach (var arg in Args)
                hash = hash * 31 + (arg?.GetHashCode() ?? 0);
            return hash;
        }
    }
}

/// <summary>
///     Equatable diagnostic snapshot for incremental generator pipelines.
/// </summary>
internal readonly record struct DiagnosticInfo(
    DiagnosticDescriptor Descriptor,
    LocationInfo Location,
    EquatableMessageArgs MessageArgs)
{
    public bool IsDefault => Descriptor is null;
    public bool IsError => Descriptor is { DefaultSeverity: DiagnosticSeverity.Error };

    public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, Location location, params object?[] args)
    {
        return new DiagnosticInfo(descriptor, LocationInfo.From(location), new EquatableMessageArgs([.. args]));
    }

    public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, ISymbol symbol, params object?[] args)
    {
        var location = symbol.Locations.FirstOrDefault() ?? Microsoft.CodeAnalysis.Location.None;
        return Create(descriptor, location, args);
    }

    public Diagnostic ToDiagnostic()
    {
        if (Descriptor is null)
            throw new InvalidOperationException("Cannot convert default DiagnosticInfo to a Diagnostic.");

        var location = Location.ToLocation();
        return MessageArgs.IsEmpty
            ? Diagnostic.Create(Descriptor, location)
            : Diagnostic.Create(Descriptor, location, [.. MessageArgs.Args]);
    }
}

/// <summary>
///     Railway-oriented value + accumulated diagnostics carrier for incremental pipelines.
/// </summary>
internal readonly struct DiagnosticFlow<T> : IEquatable<DiagnosticFlow<T>>
{
    public T? Value { get; }
    public EquatableArray<DiagnosticInfo> Diagnostics { get; }

    public bool HasErrors
    {
        get
        {
            foreach (var d in Diagnostics.AsImmutableArray())
            {
                if (d.IsError)
                    return true;
            }

            return false;
        }
    }

    [MemberNotNullWhen(true, nameof(Value))]
    public bool IsSuccess => Value is not null && !HasErrors;

    public bool IsFailed => !IsSuccess;

    internal DiagnosticFlow(T? value, EquatableArray<DiagnosticInfo> diagnostics)
    {
        Value = value;
        Diagnostics = diagnostics;
    }

    public DiagnosticFlow<TNext> Then<TNext>(Func<T, DiagnosticFlow<TNext>> next)
    {
        if (IsFailed || Value is null)
            return new DiagnosticFlow<TNext>(default, Diagnostics);

        var result = next(Value);
        return new DiagnosticFlow<TNext>(result.Value, MergeDiagnostics(Diagnostics, result.Diagnostics));
    }

    public DiagnosticFlow<TNext> Select<TNext>(Func<T, TNext> map)
    {
        return IsFailed || Value is null
            ? new DiagnosticFlow<TNext>(default, Diagnostics)
            : new DiagnosticFlow<TNext>(map(Value), Diagnostics);
    }

    public DiagnosticFlow<T> Warn(DiagnosticInfo warning)
    {
        return new DiagnosticFlow<T>(Value, AppendDiagnostic(Diagnostics, warning));
    }

    public T? ValueOrDefault(T? defaultValue = default) => IsSuccess ? Value : defaultValue;

    public bool Equals(DiagnosticFlow<T> other)
    {
        return EqualityComparer<T?>.Default.Equals(Value, other.Value) &&
               Diagnostics.Equals(other.Diagnostics);
    }

    public override bool Equals(object? obj) => obj is DiagnosticFlow<T> other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            var valueHash = Value is null ? 0 : EqualityComparer<T>.Default.GetHashCode(Value);
            return (valueHash * 31) + Diagnostics.GetHashCode();
        }
    }

    public static bool operator ==(DiagnosticFlow<T> left, DiagnosticFlow<T> right) => left.Equals(right);
    public static bool operator !=(DiagnosticFlow<T> left, DiagnosticFlow<T> right) => !left.Equals(right);

    private static EquatableArray<DiagnosticInfo> MergeDiagnostics(
        EquatableArray<DiagnosticInfo> first,
        EquatableArray<DiagnosticInfo> second)
    {
        if (first.IsEmpty) return second;
        if (second.IsEmpty) return first;

        var builder = ImmutableArray.CreateBuilder<DiagnosticInfo>(first.Length + second.Length);
        builder.AddRange(first.AsImmutableArray());
        builder.AddRange(second.AsImmutableArray());
        return builder.ToImmutable().AsEquatableArray();
    }

    private static EquatableArray<DiagnosticInfo> AppendDiagnostic(
        EquatableArray<DiagnosticInfo> array,
        DiagnosticInfo item)
    {
        if (array.IsEmpty)
            return ImmutableArray.Create(item).AsEquatableArray();

        var builder = ImmutableArray.CreateBuilder<DiagnosticInfo>(array.Length + 1);
        builder.AddRange(array.AsImmutableArray());
        builder.Add(item);
        return builder.ToImmutable().AsEquatableArray();
    }
}

/// <summary>
///     Factory methods for <see cref="DiagnosticFlow{T}" />.
/// </summary>
internal static class DiagnosticFlow
{
    public static DiagnosticFlow<T> Ok<T>(T value) => new(value, default);

    public static DiagnosticFlow<T> Fail<T>(DiagnosticInfo error) =>
        new(default, ImmutableArray.Create(error).AsEquatableArray());

    public static DiagnosticFlow<T> Fail<T>() => new(default, default);

    public static DiagnosticFlow<T> Fail<T>(EquatableArray<DiagnosticInfo> errors) =>
        new(default, errors);

    public static DiagnosticFlow<ImmutableArray<TItem>> Collect<TItem>(IEnumerable<DiagnosticFlow<TItem>> flows)
    {
        var values = ImmutableArray.CreateBuilder<TItem>();
        var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
        var hasErrors = false;

        foreach (var flow in flows)
        {
            foreach (var d in flow.Diagnostics.AsImmutableArray())
            {
                diagnostics.Add(d);
                if (d.IsError)
                    hasErrors = true;
            }

            if (flow is { IsSuccess: true, Value: not null })
                values.Add(flow.Value);
        }

        var diagArray = diagnostics.Count > 0 ? diagnostics.ToImmutable().AsEquatableArray() : default;

        return hasErrors
            ? new DiagnosticFlow<ImmutableArray<TItem>>(ImmutableArray<TItem>.Empty, diagArray)
            : new DiagnosticFlow<ImmutableArray<TItem>>(values.ToImmutable(), diagArray);
    }
}
