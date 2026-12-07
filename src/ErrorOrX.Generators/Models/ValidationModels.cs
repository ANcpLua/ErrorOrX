namespace ErrorOr.Generators;

/// <summary>
///     Represents a property on a validatable type. The validation attributes are NOT carried here —
///     the generated <c>ValidatablePropertyInfo</c> recovers them at runtime from the
///     <c>[DynamicallyAccessedMembers]</c>-rooted <see cref="System.Type" /> (trim-safe), so only the
///     compile-time "is this property validatable?" gate decision needs to flow through the pipeline.
/// </summary>
internal readonly record struct ValidatablePropertyDescriptor(string Name);

/// <summary>
///     Represents a type that requires validation, along with its validatable properties.
/// </summary>
internal readonly record struct ValidatableTypeDescriptor(
    string TypeFqn,
    EquatableArray<ValidatablePropertyDescriptor> Properties);
