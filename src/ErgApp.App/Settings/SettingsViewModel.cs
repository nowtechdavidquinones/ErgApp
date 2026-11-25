using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;

namespace ErgApp.App.Settings;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IThemeSettings _themeSettings;
    private readonly ISimulationSettings _simulationSettings;
    private readonly INavigator _navigator;
    private readonly ILanguageSettings _languageSettings;

    public SettingsViewModel(IThemeSettings themeSettings, ISimulationSettings simulationSettings, INavigator navigator, ILanguageSettings languageSettings, IAppInfo appInfo)
    {
        ArgumentNullException.ThrowIfNull(appInfo);
        VersionText = Localized.Format(AppResources.AppVersion, appInfo.VersionString, appInfo.BuildString);
        _navigator = navigator;
        _languageSettings = languageSettings;
        string? selectedLanguage = languageSettings.Selected;
        Languages =
        [
            new LanguageOptionViewModel(null, AppResources.LanguageSystem, selectedLanguage is null, ChooseLanguage),
            .. SupportedLanguages.All.Select(language => new LanguageOptionViewModel(language.CultureName, language.NativeName, selectedLanguage == language.CultureName, ChooseLanguage)),
        ];
        _themeSettings = themeSettings;
        _simulationSettings = simulationSettings;
        UsesSimulatedErgs = simulationSettings.IsSimulating;
        AppTheme current = themeSettings.Current;
        IsSystemTheme = current == AppTheme.Unspecified;
        IsDarkTheme = current == AppTheme.Dark;
        IsLightTheme = current == AppTheme.Light;
    }

    public IReadOnlyList<LanguageOptionViewModel> Languages { get; }

    public string VersionText { get; }

    [ObservableProperty]
    public partial bool IsSystemTheme { get; set; }

    [ObservableProperty]
    public partial bool IsDarkTheme { get; set; }

    [ObservableProperty]
    public partial bool IsLightTheme { get; set; }

    [ObservableProperty]
    public partial bool UsesSimulatedErgs { get; set; }

    private void ChooseLanguage(LanguageOptionViewModel option)
    {
        if (option.CultureName != _languageSettings.Selected)
        {
            _languageSettings.Choose(option.CultureName);
        }
    }

    [RelayCommand]
    private Task TestPm5Async() => _navigator.GoToAsync(Routes.ErgTest);

    [RelayCommand]
    private Task OpenDiagnosticsAsync() => _navigator.GoToAsync(Routes.Diagnostics);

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
