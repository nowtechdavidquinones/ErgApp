using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;

namespace ErgApp.App.Settings;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IThemeSettings _themeSettings;
    private readonly ISimulationSettings _simulationSettings;
    private readonly INavigator _navigator;

    public SettingsViewModel(IThemeSettings themeSettings, ISimulationSettings simulationSettings, INavigator navigator)
    {
        _navigator = navigator;
        _themeSettings = themeSettings;
        _simulationSettings = simulationSettings;
        UsesSimulatedErgs = simulationSettings.IsSimulating;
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

    [ObservableProperty]
    public partial bool UsesSimulatedErgs { get; set; }

    [RelayCommand]
    private Task TestPm5Async() => _navigator.GoToAsync(Routes.ErgTest);

    partial void OnUsesSimulatedErgsChanged(bool value) => _simulationSettings.Choose(value);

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
