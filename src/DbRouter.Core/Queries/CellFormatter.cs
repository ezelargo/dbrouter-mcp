using System.Globalization;

namespace DbRouter.Core.Queries;

/// <summary>Turns a database value into text within the limits, the same on every machine.</summary>
public static class CellFormatter
{
    public static string Format(object? value, QueryOptions options) => value switch
    {
        null or DBNull => "NULL",
        byte[] bytes => Binary(bytes, options.MaxBinaryBytes),
        string text => Cut(text, options.MaxCellChars),
        DateTime date => date.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
        DateTimeOffset date => date.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF zzz", CultureInfo.InvariantCulture),
        IFormattable number => Cut(number.ToString(null, CultureInfo.InvariantCulture), options.MaxCellChars),
        _ => Cut(value.ToString() ?? "NULL", options.MaxCellChars),
    };

    private static string Cut(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }

        // Never leave half of a character made of two parts.
        var end = char.IsHighSurrogate(text[max - 1]) ? max - 1 : max;
        return string.Create(CultureInfo.InvariantCulture, $"{text.AsSpan(0, end)}… ({text.Length} characters)");
    }

    private static string Binary(byte[] bytes, int max) =>
        bytes.Length <= max
            ? "0x" + Convert.ToHexString(bytes)
            : string.Create(
                CultureInfo.InvariantCulture, $"0x{Convert.ToHexString(bytes.AsSpan(0, max))}… ({bytes.Length} bytes)");
}
