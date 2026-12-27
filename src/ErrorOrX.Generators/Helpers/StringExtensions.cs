namespace ErrorOr.Generators;

/// <summary>
///     Pure string, identifier, and type-name utilities for the ErrorOrX source generators.
/// </summary>
internal static class StringExtensions
{
    private const string GlobalPrefix = "global::";
    private const string NullableOpenPrefix = "System.Nullable<";

    public static bool ContainsOrdinal(this string? value, string? substring) =>
        value is not null && substring is not null && value.IndexOf(substring, StringComparison.Ordinal) >= 0;

    public static bool StartsWithOrdinal(this string? value, string prefix) =>
        value is not null && value.StartsWith(prefix, StringComparison.Ordinal);

    public static bool StartsWithIgnoreCase(this string? value, string prefix) =>
        value is not null && value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

    public static bool EndsWithOrdinal(this string? value, string suffix) =>
        value is not null && value.EndsWith(suffix, StringComparison.Ordinal);

    public static int IndexOfOrdinal(this string? value, string substring) =>
        value is null ? -1 : value.IndexOf(substring, StringComparison.Ordinal);

    public static string StripGlobalPrefix(this string typeFqn) =>
        typeFqn.StartsWith(GlobalPrefix, StringComparison.Ordinal)
            ? typeFqn[GlobalPrefix.Length..]
            : typeFqn;

    public static string NormalizeTypeName(this string typeFqn)
    {
        var result = typeFqn.Replace(GlobalPrefix, string.Empty);
        return result.EndsWith("?", StringComparison.Ordinal) ? result[..^1] : result;
    }

    public static string UnwrapNullable(this string typeFqn, bool unwrap = true)
    {
        if (!unwrap)
            return typeFqn;

        if (typeFqn.EndsWith("?", StringComparison.Ordinal))
            return typeFqn[..^1];

        var normalized = typeFqn.NormalizeTypeName();
        return normalized.StartsWith(NullableOpenPrefix, StringComparison.Ordinal) &&
               normalized.EndsWith(">", StringComparison.Ordinal)
            ? normalized[NullableOpenPrefix.Length..^1]
            : typeFqn;
    }

    public static string ExtractShortTypeName(this string typeFqn)
    {
        var normalized = typeFqn.StripGlobalPrefix();
        var isArray = normalized.EndsWith("[]", StringComparison.Ordinal);
        var baseName = isArray ? normalized[..^2] : normalized;

        if (baseName.StartsWith("::", StringComparison.Ordinal))
            baseName = baseName[2..];

        var lastDot = baseName.LastIndexOf('.');
        var shortName = lastDot >= 0 ? baseName[(lastDot + 1)..] : baseName;
        return isArray ? shortName + "[]" : shortName;
    }

    public static bool TypeNamesEqual(this string type1, string type2) =>
        GetComparableTypeName(type1) == GetComparableTypeName(type2);

    public static bool IsStringType(this string typeFqn) =>
        typeFqn.TypeNamesEqual("string");

    public static bool IsPrimitiveJsonType(this string typeFqn) =>
        GetComparableTypeName(typeFqn) is "string" or "int" or "long" or "bool" or "double" or "decimal";

    public static string StripSuffix(this string value, string suffix) =>
        value.EndsWith(suffix, StringComparison.Ordinal) ? value[..^suffix.Length] : value;

    public static string SanitizeIdentifier(this string name)
    {
        if (string.IsNullOrEmpty(name))
            return "_";

        var sb = new StringBuilder(name.Length);
        foreach (var c in name)
            sb.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');

        return sb.ToString();
    }

    public static string EscapeCSharpString(this string s)
    {
        if (string.IsNullOrEmpty(s))
            return string.Empty;

        var needsEscape = false;
        foreach (var ch in s)
        {
            if (ch is '"' or '\\' || char.IsControl(ch))
            {
                needsEscape = true;
                break;
            }
        }

        if (!needsEscape)
            return s;

        var sb = new StringBuilder(s.Length + 8);
        foreach (var ch in s)
        {
            switch (ch)
            {
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '\0':
                    sb.Append("\\0");
                    break;
                case '\a':
                    sb.Append("\\a");
                    break;
                case '\b':
                    sb.Append("\\b");
                    break;
                case '\f':
                    sb.Append("\\f");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                case '\v':
                    sb.Append("\\v");
                    break;
                default:
                    if (char.IsControl(ch))
                    {
                        sb.Append("\\u");
                        sb.Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(ch);
                    }

                    break;
            }
        }

        return sb.ToString();
    }

    public static string? GetCSharpKeyword(this string typeName) =>
        GetCSharpKeywordCore(typeName.NormalizeTypeName());

    private static string GetComparableTypeName(string typeName)
    {
        var normalized = typeName.NormalizeTypeName();
        return GetCSharpKeywordCore(normalized) ?? normalized;
    }

    private static string? GetCSharpKeywordCore(string normalized)
    {
        return normalized switch
        {
            "System.Int32" or "Int32" => "int",
            "System.Int64" or "Int64" => "long",
            "System.Int16" or "Int16" => "short",
            "System.Byte" or "Byte" => "byte",
            "System.SByte" or "SByte" => "sbyte",
            "System.UInt32" or "UInt32" => "uint",
            "System.UInt64" or "UInt64" => "ulong",
            "System.UInt16" or "UInt16" => "ushort",
            "System.Single" or "Single" => "float",
            "System.Double" or "Double" => "double",
            "System.Decimal" or "Decimal" => "decimal",
            "System.Boolean" or "Boolean" => "bool",
            "System.String" or "String" => "string",
            "System.Char" or "Char" => "char",
            "System.Object" or "Object" => "object",
            "System.Void" or "Void" => "void",
            _ => null
        };
    }
}
