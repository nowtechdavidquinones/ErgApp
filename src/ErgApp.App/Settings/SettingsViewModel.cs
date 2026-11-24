using CommunityToolkit.Mvvm.ComponentModel;

namespace ErgApp.App.Settings;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IThemeSettings _themeSettings;

    public SettingsViewModel(IThemeSettings themeSettings)
    {
        _themeSettings = themeSettings;
        AppTheme current = themeSettings.Current;
        IsSystemTheme = current == AppTheme.Unspecified;
        IsDarkTheme = current == AppTheme.Dark;
        IsLightTheme = current == AppTheme.Light;
    }

    [ObservableProperty]
    public partial bool IsSystemTheme { get; set; }

    [ObservableProperty]
    public partial bool IsDarkTheme { get; set; }

    [ObservableProperty]
    public partial bool IsLightTheme { get; set; }

    partial void OnIsSystemThemeChanged(bool value) => ApplyWhenChosen(value, AppTheme.Unspecified);

    partial void OnIsDarkThemeChanged(bool value) => ApplyWhenChosen(value, AppTheme.Dark);

    partial void OnIsLightThemeChanged(bool value) => ApplyWhenChosen(value, AppTheme.Light);

    private void ApplyWhenChosen(bool isChosen, AppTheme theme)
    {
        if (isChosen && _themeSettings.Current != theme)
        {
            _themeSettings.Apply(theme);
        }
    }
}
