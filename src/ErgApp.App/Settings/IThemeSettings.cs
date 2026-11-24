namespace ErgApp.App.Settings;

public interface IThemeSettings
{
    AppTheme Current { get; }

    void Apply(AppTheme theme);
}
