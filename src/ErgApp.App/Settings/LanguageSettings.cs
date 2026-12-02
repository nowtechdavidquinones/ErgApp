using System.Globalization;

using ErgApp.App.Resources.Strings;

namespace ErgApp.App.Settings;

public sealed class LanguageSettings(IPreferences preferences) : ILanguageSettings
{
    private const string LanguageKey = "language";

    private static readonly CultureInfo s_phoneCulture = CultureInfo.CurrentUICulture;
    private static readonly CultureInfo s_phoneFormatCulture = CultureInfo.CurrentCulture;

    public string? Selected
    {
        get
        {
            string? saved = preferences.Get<string?>(LanguageKey, null);
            return SupportedLanguages.IsSupported(saved) ? saved : null;
        }
    }

    public void ApplySaved() => Apply(Selected);

    public void Choose(string? cultureName)
    {
        string? supported = SupportedLanguages.IsSupported(cultureName) ? cultureName : null;
        if (supported is null)
        {
            preferences.Remove(LanguageKey);
        }
        else
        {
            preferences.Set(LanguageKey, supported);
        }

        Apply(supported);
        if (Microsoft.Maui.Controls.Application.Current is App { Windows: [Window window, ..] } app)
        {
            window.Page = app.CreateShell();
        }
    }

    private static void Apply(string? cultureName)
    {
        CultureInfo uiCulture = cultureName is null ? s_phoneCulture : CultureInfo.GetCultureInfo(cultureName);
        CultureInfo formatCulture = cultureName is null ? s_phoneFormatCulture : uiCulture;
        CultureInfo.DefaultThreadCurrentUICulture = uiCulture;
        CultureInfo.DefaultThreadCurrentCulture = formatCulture;
        CultureInfo.CurrentUICulture = uiCulture;
        CultureInfo.CurrentCulture = formatCulture;
        AppResources.Culture = uiCulture;
    }
}
