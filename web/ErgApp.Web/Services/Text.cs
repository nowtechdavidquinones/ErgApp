using System.Globalization;

namespace ErgApp.Web.Services;

/// <summary>Fills a text of the panel's resources with its values, in the panel's language.</summary>
public static class Text
{
    public static string Format(string format, params object?[] values) => string.Format(CultureInfo.CurrentCulture, format, values);

    /// <summary>A count in words: «{0} entreno|{0} entrenos», the first for one and the second for any other number.</summary>
    public static string Count(string forms, int count)
    {
        ArgumentNullException.ThrowIfNull(forms);
        string[] parts = forms.Split('|');
        return Format(count == 1 || parts.Length == 1 ? parts[0] : parts[1], count);
    }
}
