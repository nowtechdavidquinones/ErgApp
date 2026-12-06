using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Notices;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;
using ErgApp.Application.HeartRate;
using ErgApp.Domain.Measures;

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
    private readonly IHeartRateSettings _heartRateSettings;
    private readonly IHeartRateMonitors _monitors;
    private readonly TimeProvider _timeProvider;
    private readonly IDialogs _dialogs;
    private readonly CloudConnection _cloud;
    private readonly IVoiceSettings _voiceSettings;

    public SettingsViewModel(IThemeSettings themeSettings, ISimulationSettings simulationSettings, INavigator navigator, ILanguageSettings languageSettings, IAppInfo appInfo, IStartSettings startSettings, IBatteryOptimization battery, INoticeSettings noticeSettings, ILocalNotifier notifier, PushRegistration push, IHeartRateSettings heartRateSettings, IHeartRateMonitors monitors, TimeProvider timeProvider, IPowerSettings powerSettings, IDialogs dialogs, CloudConnection cloud, IVoiceSettings voiceSettings)
    {
        _voiceSettings = voiceSettings;
        SpeaksDuringWorkout = voiceSettings.Speaks;
        _dialogs = dialogs;
        _cloud = cloud;
        ArgumentNullException.ThrowIfNull(powerSettings);
        Ftps = [.. PowerSettings.Machines.Select(machine => new FtpEntryViewModel(machine, Workout.WorkoutFormat.MachineName(machine), powerSettings))];
        FtpHint = Localized.Format(AppResources.FtpHint, global::ErgApp.Application.Workouts.Ftps.Lowest, global::ErgApp.Application.Workouts.Ftps.Highest);
        _heartRateSettings = heartRateSettings;
        _monitors = monitors;
        _timeProvider = timeProvider;
        MaxHeartRateText = heartRateSettings.MaximumHeartRate?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        ShowHeartRate();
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

    /// <summary>The account at the top of the profile: who is signed in and in which box, or nobody.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSignedOut))]
    public partial bool IsSignedIn { get; private set; }

    public bool IsSignedOut => !IsSignedIn;

    [ObservableProperty]
    public partial string AccountName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string AccountDetail { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string AccountInitials { get; private set; } = string.Empty;

    public string CountdownText => Countdowns.FirstOrDefault(option => option.Seconds == _startSettings.CountdownSeconds)?.Name ?? string.Empty;

    public string ThemeText => _themeSettings.Current switch
    {
        AppTheme.Dark => AppResources.ThemeDark,
        AppTheme.Light => AppResources.ThemeLight,
        _ => AppResources.ThemeSystem,
    };

    public string LanguageText => Languages.FirstOrDefault(option => option.CultureName == _languageSettings.Selected)?.Name ?? AppResources.LanguageSystem;

    public string MonitorSummary => HasMonitor ? MonitorName : AppResources.ProfileMonitorNone;

    /// <summary>Everything the profile shows in its rows, read again when it comes back on screen.</summary>
    public async Task RefreshAsync()
    {
        RefreshBattery();
        ShowHeartRate();
        OnPropertyChanged(nameof(CountdownText));
        OnPropertyChanged(nameof(ThemeText));
        OnPropertyChanged(nameof(LanguageText));
        OnPropertyChanged(nameof(MonitorSummary));
        CloudSession? session = await _cloud.CurrentAsync(CancellationToken.None);
        CloudAccount? account = session?.Account;
        IsSignedIn = account is not null;
        if (account is null)
        {
            AccountName = AppResources.ProfileNoAccount;
            AccountDetail = AppResources.AccountSettingsHint;
            AccountInitials = string.Empty;
            return;
        }

        CloudBox? box = account.Boxes.FirstOrDefault(candidate => candidate.BoxId == session!.ActiveBoxId) ?? account.Boxes.FirstOrDefault(candidate => candidate.IsActive);
        AccountName = account.DisplayName;
        AccountDetail = box is null ? account.Email : $"{box.Name} · {account.Email}";
        AccountInitials = InitialsOf(account.DisplayName);
    }

    private static string InitialsOf(string name) =>
        string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(word => char.ToUpper(word[0], CultureInfo.CurrentCulture)));

    [RelayCommand]
    private async Task ChooseCountdownAsync()
    {
        string? chosen = await _dialogs.ChooseAsync(AppResources.ProfileChooseCountdown, AppResources.Cancel, [.. Countdowns.Select(option => option.Name)]);
        CountdownOptionViewModel? option = Countdowns.FirstOrDefault(candidate => candidate.Name == chosen);
        if (option is not null)
        {
            ChooseCountdown(option);
            OnPropertyChanged(nameof(CountdownText));
        }
    }

    [RelayCommand]
    private async Task ChooseThemeAsync()
    {
        string? chosen = await _dialogs.ChooseAsync(AppResources.ProfileChooseTheme, AppResources.Cancel, [AppResources.ThemeSystem, AppResources.ThemeDark, AppResources.ThemeLight]);
        if (chosen is null)
        {
            return;
        }

        IsSystemTheme = chosen == AppResources.ThemeSystem;
        IsDarkTheme = chosen == AppResources.ThemeDark;
        IsLightTheme = chosen == AppResources.ThemeLight;
        OnPropertyChanged(nameof(ThemeText));
    }

    [RelayCommand]
    private async Task ChooseLanguageAsync()
    {
        string? chosen = await _dialogs.ChooseAsync(AppResources.ProfileChooseLanguage, AppResources.Cancel, [.. Languages.Select(option => option.Name)]);
        LanguageOptionViewModel? option = Languages.FirstOrDefault(candidate => candidate.Name == chosen);
        if (option is not null)
        {
            ChooseLanguage(option);
        }
    }

    [RelayCommand]
    private Task OpenYourDataAsync() => _navigator.GoToAsync(Routes.YourData);

    [RelayCommand]
    private Task OpenMonitorAsync() => _navigator.GoToAsync(Routes.HeartRateMonitor);

    [RelayCommand]
    private Task OpenLiveFiguresAsync() => _navigator.GoToAsync(Routes.LiveFigures);

    [RelayCommand]
    private Task OpenLogbookAsync() => _navigator.GoToAsync(Routes.Logbook);

    /// <summary>A test push to this phone, saying what is missing when it cannot come.</summary>
    [RelayCommand]
    private async Task TestNoticesAsync(CancellationToken cancellationToken)
    {
        PushCheck check = await _push.TestAsync(cancellationToken);
        string message = check switch
        {
            PushCheck.Sent => AppResources.PushTestSent,
            PushCheck.NotWanted => AppResources.PushTestNotWanted,
            PushCheck.NoPushService => AppResources.PushTestNoService,
            PushCheck.ServerNotReady => AppResources.PushTestServerOff,
            PushCheck.PhoneUnknown or PushCheck.NotSent => AppResources.PushTestNotSent,
            PushCheck.NoAccount => AppResources.LogbookSignIn,
            _ => AppResources.AdminOffline,
        };
        await _dialogs.AlertAsync(AppResources.PushTest, message, AppResources.Close);
    }

    /// <summary>The phone says each segment's figures and the rests during the workout.</summary>
    [ObservableProperty]
    public partial bool SpeaksDuringWorkout { get; set; }

    partial void OnSpeaksDuringWorkoutChanged(bool value) => _voiceSettings.Speaks = value;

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

    /// <summary>The athlete's FTP on each machine, for the targets as a % of it.</summary>
    public IReadOnlyList<FtpEntryViewModel> Ftps { get; }

    public string FtpHint { get; }

    /// <summary>The maximum heart rate for the zones; empty uses 220 minus the age from the profile.</summary>
    [ObservableProperty]
    public partial string MaxHeartRateText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MaxHeartRateHint { get; private set; } = string.Empty;

    /// <summary>The strap or watch the workouts take the heart rate from.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMonitor))]
    [NotifyPropertyChangedFor(nameof(MonitorSummary))]
    public partial string MonitorName { get; private set; } = string.Empty;

    public bool HasMonitor => MonitorName.Length > 0;

    [ObservableProperty]
    public partial string MonitorStatus { get; private set; } = string.Empty;

    public System.Collections.ObjectModel.ObservableCollection<MonitorOptionViewModel> FoundMonitors { get; } = [];

    partial void OnMaxHeartRateTextChanged(string value)
    {
        string text = value.Trim();
        if (text.Length == 0)
        {
            _heartRateSettings.MaximumHeartRate = null;
        }
        else if (int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int maximum) && HeartRateZones.IsSensibleMaximum(maximum))
        {
            _heartRateSettings.MaximumHeartRate = maximum;
        }

        ShowHeartRate();
    }

    private void ShowHeartRate()
    {
        DateOnly today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        int? maximum = _heartRateSettings.EffectiveMaximum(today);
        MaxHeartRateHint = _heartRateSettings.MaximumHeartRate is not null || maximum is null
            ? Localized.Format(AppResources.HeartRateMaxHint, HeartRateZones.LowestMaximum, HeartRateZones.HighestMaximum)
            : Localized.Format(AppResources.HeartRateMaxEstimated, maximum.Value);
        MonitorName = _heartRateSettings.MonitorName ?? string.Empty;
    }

    [RelayCommand]
    private async Task FindMonitorsAsync(CancellationToken cancellationToken)
    {
        FoundMonitors.Clear();
        MonitorStatus = AppResources.HeartRateSearching;
        try
        {
            await foreach (HeartRateDevice device in _monitors.ScanAsync(cancellationToken))
            {
                FoundMonitors.Add(new MonitorOptionViewModel(device, ChooseMonitor));
            }

            MonitorStatus = FoundMonitors.Count == 0 ? AppResources.HeartRateNoneFound : AppResources.HeartRateChooseOne;
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            MonitorStatus = AppResources.HeartRateSearchFailed;
        }
    }

    private void ChooseMonitor(HeartRateDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        _heartRateSettings.MonitorId = device.Id;
        _heartRateSettings.MonitorName = device.Name;
        FoundMonitors.Clear();
        MonitorStatus = Localized.Format(AppResources.HeartRateChosen, device.Name);
        ShowHeartRate();
    }

    [RelayCommand]
    private void ForgetMonitor()
    {
        _heartRateSettings.MonitorId = null;
        _heartRateSettings.MonitorName = null;
        MonitorStatus = string.Empty;
        ShowHeartRate();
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

/// <summary>A strap or watch found nearby, to choose it.</summary>
public sealed partial class MonitorOptionViewModel(HeartRateDevice device, Action<HeartRateDevice> choose)
{
    public string Name { get; } = device.Name;

    [RelayCommand]
    private void Choose() => choose(device);
}
