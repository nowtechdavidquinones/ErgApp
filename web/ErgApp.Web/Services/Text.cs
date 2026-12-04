using System.Globalization;

namespace ErgApp.Web.Services;

/// <summary>Fills a text of the panel's resources with its values, in the panel's language.</summary>
public static class Text
{
    public static string Format(string format, params object?[] values) => string.Format(CultureInfo.CurrentCulture, format, values);
}
