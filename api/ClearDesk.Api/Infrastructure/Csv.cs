using System.Globalization;
using System.Text;

namespace ClearDesk.Api.Infrastructure;

/// <summary>
/// Small RFC 4180 writer. Cells that start with = + - @ or a tab are prefixed with an apostrophe,
/// so a description like "=HYPERLINK(...)" can't run as a formula when finance opens the file in Excel.
/// </summary>
public static class Csv
{
    public static string Write(IEnumerable<string> header, IEnumerable<IEnumerable<object?>> rows)
    {
        var sb = new StringBuilder();
        AppendRow(sb, header);
        foreach (var row in rows)
        {
            AppendRow(sb, row);
        }
        return sb.ToString();
    }

    private static void AppendRow(StringBuilder sb, IEnumerable<object?> cells)
    {
        var first = true;
        foreach (var cell in cells)
        {
            if (!first)
            {
                sb.Append(',');
            }
            first = false;
            sb.Append(Escape(Format(cell)));
        }
        sb.Append("\r\n");
    }

    internal static string Format(object? value) => value switch
    {
        null => "",
        decimal d => d.ToString("0.##", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime d => d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    internal static string Escape(string value)
    {
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            // Plain negative numbers are safe and common in finance exports; keep them as numbers.
            if (!(value[0] == '-' && decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _)))
            {
                value = "'" + value;
            }
        }

        var needsQuotes = value.IndexOfAny([',', '"', '\r', '\n']) >= 0;
        return needsQuotes ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }
}
