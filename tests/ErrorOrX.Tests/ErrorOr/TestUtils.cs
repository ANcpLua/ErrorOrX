using System.Globalization;

namespace ErrorOrX.Tests.ErrorOr;

public static class Convert
{
    public static ErrorOr<string> ToString(int num)
    {
        return num.ToString(CultureInfo.InvariantCulture);
    }

    public static ErrorOr<int> ToInt(string str)
    {
        if (int.TryParse(str, out var value)) return value;
        return Error.Validation("Convert.ToInt", $"Cannot parse '{str}' as int");
    }

    public static Task<ErrorOr<int>> ToIntAsync(string str)
    {
        return Task.FromResult(ToInt(str));
    }

    public static Task<ErrorOr<string>> ToStringAsync(int num)
    {
        return Task.FromResult(ToString(num));
    }
}
