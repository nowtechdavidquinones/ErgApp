using System.Text;

namespace ErgApp.Application.Export;

/// <summary>
/// A table written as CSV for a spreadsheet: semicolons between cells (numbers keep the phone's decimal comma),
/// quotes where a cell needs them, and nothing a spreadsheet would run as a formula — a cell that starts like one gets
/// an apostrophe in front, so a name such as «=HYPERLINK(…)» stays text.
/// </summary>
public static class CsvTable
{
    public const char Separator = ';';

    /// <summary>The bytes of the file, with the mark that tells spreadsheets it is UTF-8 (accents, «ñ»).</summary>
    public static byte[] ToFile(IReadOnlyList<string> header, IEnumerable<IReadOnlyList<string?>> rows)
        => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Write(header, rows))];

    public static string Write(IReadOnlyList<string> header, IEnumerable<IReadOnlyList<string?>> rows)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(rows);
        StringBuilder text = new();
        Line(text, header);
        foreach (IReadOnlyList<string?> row in rows)
        {
            Line(text, row);
        }

        return text.ToString();
    }

    public static string Cell(string? value)
    {
        string text = value ?? string.Empty;
        if (text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            text = "'" + text;
        }

        return text.IndexOfAny([Separator, '"', '\n', '\r', ',']) >= 0 ? $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : text;
    }

    private static void Line(StringBuilder text, IReadOnlyList<string?> cells)
    {
        for (int index = 0; index < cells.Count; index++)
        {
            if (index > 0)
            {
                text.Append(Separator);
            }

            text.Append(Cell(cells[index]));
        }

        text.Append("\r\n");
    }
}
