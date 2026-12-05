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

    public void ApplySaved() => Apply(Selected, inThisFlowToo: false);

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

        Apply(supported, inThisFlowToo: true);
        if (Microsoft.Maui.Controls.Application.Current is App { Windows: [Window window, ..] } app)
        {
            window.Page = app.CreateShell();
        }
    }

    /// <summary>
    /// The language for texts, dates and numbers. It goes in the defaults every thread falls back on: setting the
    /// current culture would only hold for the flow that sets it (it is carried like an async local and undone when that
    /// flow ends), so a language chosen in Settings left dates and numbers in the old one until the app restarted. The
    /// flow that chooses it gets it too, for the screens it rebuilds at once.
    /// </summary>
    private static void Apply(string? cultureName, bool inThisFlowToo)
    {
        CultureInfo uiCulture = cultureName is null ? s_phoneCulture : CultureInfo.GetCultureInfo(cultureName);
        CultureInfo formatCulture = cultureName is null ? s_phoneFormatCulture : uiCulture;
        CultureInfo.DefaultThreadCurrentUICulture = uiCulture;
        CultureInfo.DefaultThreadCurrentCulture = formatCulture;
        AppResources.Culture = uiCulture;
        if (inThisFlowToo)
        {
            CultureInfo.CurrentUICulture = uiCulture;
            CultureInfo.CurrentCulture = formatCulture;
        }
    }
}
