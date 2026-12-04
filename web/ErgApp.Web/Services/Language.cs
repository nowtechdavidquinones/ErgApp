using System.Globalization;

namespace ErgApp.Web.Services;

/// <summary>
/// The panel's languages, as the app's: Spanish, Catalan, English and French. The choice is kept in this browser; the
/// first time the browser's own language decides, and Spanish when it is none of them.
/// </summary>
public static class Language
{
    public const string Spanish = "es";
    public const string Catalan = "ca";
    public const string English = "en";
    public const string French = "fr";

    public static IReadOnlyList<string> All { get; } = [Spanish, Catalan, English, French];

    /// <summary>The panel's language for a browser's tag (es-ES, ca, en-US…), Spanish when it is none of the four.</summary>
    public static string Of(string? tag)
    {
        string code = (tag ?? string.Empty).Trim().Split('-', '_')[0].ToLowerInvariant();
        return All.Contains(code) ? code : Spanish;
    }

    /// <summary>The culture for texts, dates and numbers in that language (with the region the box most likely uses).</summary>
    public static CultureInfo CultureOf(string code) => CultureInfo.GetCultureInfo(Of(code) switch
    {
        Catalan => "ca-ES",
        English => "en-GB",
        French => "fr-FR",
        _ => "es-ES",
    });

    /// <summary>How each language calls itself, for the selector.</summary>
    public static string NameOf(string code) => Of(code) switch
    {
        Catalan => "Català",
        English => "English",
        French => "Français",
        _ => "Español",
    };

    public static string Current => Of(CultureInfo.CurrentUICulture.Name);

    public static void Apply(string code)
    {
        CultureInfo culture = CultureOf(code);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
