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
}
