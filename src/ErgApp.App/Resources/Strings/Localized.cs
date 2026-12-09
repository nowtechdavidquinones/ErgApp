using System.Globalization;
using System.Resources;

[assembly: NeutralResourcesLanguage("en")]

namespace ErgApp.App.Resources.Strings;

public static class Localized
{
    public static string Format(string format, params object?[] arguments)
    {
        return string.Format(CultureInfo.CurrentCulture, format, arguments);
    }

    /// <summary>
    /// A count said in words: the text holds the singular and the plural apart with «|» («{0} entreno|{0} entrenos»);
    /// one takes the first, any other number the second (a text with no «|» is the same for both).
    /// </summary>
    public static string Count(string forms, int count)
    {
        ArgumentNullException.ThrowIfNull(forms);
        string[] parts = forms.Split('|');
        return Format(count == 1 || parts.Length == 1 ? parts[0] : parts[1], count);
    }
}
