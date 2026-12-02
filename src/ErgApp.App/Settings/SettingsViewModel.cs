using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Notices;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Settings;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IThemeSettings _themeSettings;
    private readonly ISimulationSettings _simulationSettings;
    private readonly INavigator _navigator;
    private readonly ILanguageSettings _languageSettings;
    private readonly IStartSettings _startSettings;
    private readonly IBatteryOptimization _battery;
    private readonly INoticeSettings _noticeSettings;
    private readonly ILocalNotifier _notifier;
    private readonly PushRegistration _push;

    public SettingsViewModel(IThemeSettings themeSettings, ISimulationSettings simulationSettings, INavigator navigator, ILanguageSettings languageSettings, IAppInfo appInfo, IStartSettings startSettings, IBatteryOptimization battery, INoticeSettings noticeSettings, ILocalNotifier notifier, PushRegistration push)
    {
        ArgumentNullException.ThrowIfNull(noticeSettings);
        _noticeSettings = noticeSettings;
        _notifier = notifier;
        _push = push;
        ShowNoticesOnPhone = noticeSettings.ShowOnPhone;
        _battery = battery;
        RefreshBattery();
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
        _startSettings = startSettings;
        int countdown = startSettings.CountdownSeconds;
        Countdowns =
        [
            .. StartSettings.Choices.Select(seconds => new CountdownOptionViewModel(
                seconds,
                seconds == 0 ? AppResources.CountdownOff : Localized.Format(AppResources.CountdownSeconds, seconds),
                seconds == countdown,
                ChooseCountdown)),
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

    public IReadOnlyList<CountdownOptionViewModel> Countdowns { get; }

    public bool ShowsBattery => _battery.IsSupported;

    /// <summary>A notification on the phone for each new notice in the inbox.</summary>
    [ObservableProperty]
    public partial bool ShowNoticesOnPhone { get; set; }

    partial void OnShowNoticesOnPhoneChanged(bool value)
    {
        _noticeSettings.ShowOnPhone = value;
        if (value)
        {
            _ = AskThenTellTheServerAsync();
            return;
        }

        _push.Kick();
    }

    /// <summary>The phone may refuse notifications (Android 13 and later); the server is told either way.</summary>
    private async Task AskThenTellTheServerAsync()
    {
        await _notifier.AskAsync();
        _push.Kick();
    }

    [ObservableProperty]
    public partial string BatteryStatus { get; private set; }

    /// <summary>Settings may come back from the phone's battery screen with a new state.</summary>
    public void RefreshBattery()
    {
        BatteryStatus = _battery.IsRestricted ? AppResources.BatteryRestricted : AppResources.BatteryFree;
    }

    [RelayCommand]
    private void OpenBatterySettings() => _battery.OpenSettings();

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
            _push.Kick();
        }
    }

    private void ChooseCountdown(CountdownOptionViewModel option)
    {
        if (option.Seconds != _startSettings.CountdownSeconds)
        {
            _startSettings.Choose(option.Seconds);
        }
    }

    [RelayCommand]
    private Task TestPm5Async() => _navigator.GoToAsync(Routes.ErgTest);

    [RelayCommand]
    private Task OpenDiagnosticsAsync() => _navigator.GoToAsync(Routes.Diagnostics);

    [RelayCommand]
    private Task OpenAccountAsync() => _navigator.GoToAsync(Routes.Account);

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
