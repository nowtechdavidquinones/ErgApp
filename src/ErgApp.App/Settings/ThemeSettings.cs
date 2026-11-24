namespace ErgApp.App.Settings;

public sealed class ThemeSettings(IPreferences preferences) : IThemeSettings
{
    private const string ThemeKey = "theme";

    public AppTheme Current
    {
        get
        {
            AppTheme saved = (AppTheme)preferences.Get(ThemeKey, (int)AppTheme.Unspecified);
            return saved is AppTheme.Light or AppTheme.Dark ? saved : AppTheme.Unspecified;
        }
    }

    public void Apply(AppTheme theme)
    {
        preferences.Set(ThemeKey, (int)theme);
        if (Microsoft.Maui.Controls.Application.Current is Microsoft.Maui.Controls.Application application)
        {
            application.UserAppTheme = theme;
        }
    }
}
