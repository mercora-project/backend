namespace Mercora.Application.Exports;

public static class CsvFormattingHelper
{
    public static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (value.Contains(',') || value.Contains('"') || value.Contains('\r') || value.Contains('\n'))
        {
            return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
        }

        return value;
    }

    public static string JoinRow(params string?[] fields)
        => string.Join(",", fields.Select(Escape));
}
