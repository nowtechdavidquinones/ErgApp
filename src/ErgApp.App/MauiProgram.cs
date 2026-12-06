using ErgApp.App.Account;
using ErgApp.App.Admin;
using ErgApp.App.Challenges;
using ErgApp.App.Composition;
using ErgApp.App.Contests;
using ErgApp.App.Diagnostics;
using ErgApp.App.ErgTest;
using ErgApp.App.Free;
using ErgApp.App.History;
using ErgApp.App.Home;
using ErgApp.App.ManualEntry;
using ErgApp.App.MyWorkouts;
using ErgApp.App.Navigation;
using ErgApp.App.Notices;
using ErgApp.App.Platform;
using ErgApp.App.Settings;
using ErgApp.App.Sharing;
using ErgApp.App.Wods;
using ErgApp.App.Workout;
using ErgApp.Infrastructure.Diagnostics;

using Microsoft.Extensions.Logging;

namespace ErgApp.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        MauiAppBuilder builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("Barlow-Regular.ttf", "BarlowRegular");
                fonts.AddFont("Barlow-SemiBold.ttf", "BarlowSemiBold");
                fonts.AddFont("BarlowCondensed-ExtraBold.ttf", "BarlowCondensedExtraBold");
                fonts.AddFont("BarlowCondensed-BlackItalic.ttf", "BarlowCondensedBlackItalic");
            })
            .ConfigureMauiHandlers(handlers =>
            {
#if ANDROID
                // Tapping the tab you are in takes you back to its first screen, as on iPhone.
                handlers.AddHandler<Shell, Platforms.Android.TabReselectShellRenderer>();
                Platforms.Android.FieldLook.Register();
#endif
            });

        DiagnosticLog diagnosticLog = StartDiagnosticLog();
        builder.Services.AddSingleton(diagnosticLog);
        builder.Logging.SetMinimumLevel(LogLevel.Debug);
        builder.Logging.AddProvider(new DiagnosticLoggerProvider(diagnosticLog));
        builder.Services.AddSingleton(Share.Default);
        builder.Services.AddSingleton(FileSystem.Current);
        builder.Services.AddSingleton(MediaPicker.Default);
        builder.Services.AddSingleton<ManualTarget>();
        builder.Services.AddTransient<ManualResultViewModel>();
        builder.Services.AddTransient<ManualResultPage>();
        builder.Services.AddTransient<DiagnosticsViewModel>();
        builder.Services.AddTransient<DiagnosticsPage>();

        builder.Services.AddErgBluetooth();
        builder.Services.AddErgWorkouts();
        builder.Services.AddCloud();
        builder.Services.AddTransient<AccountViewModel>();
        builder.Services.AddTransient<AccountPage>();
        builder.Services.AddSingleton<WodSelection>();
        builder.Services.AddSingleton<Home.LiveSelection>();
        builder.Services.AddTransient<WodViewModel>();
        builder.Services.AddTransient<WodPage>();
        builder.Services.AddSingleton<ChallengeSelection>();
        builder.Services.AddTransient<ChallengeViewModel>();
        builder.Services.AddTransient<ChallengePage>();
        builder.Services.AddSingleton(Clipboard.Default);
        builder.Services.AddSingleton<IResultCardRenderer, ResultCardRenderer>();
        builder.Services.AddTransient<ResultSharing>();
        builder.Services.AddSingleton<ContestSelection>();
        builder.Services.AddTransient<ContestViewModel>();
        builder.Services.AddTransient<ContestPage>();
        builder.Services.AddTransient<ContestEditViewModel>();
        builder.Services.AddTransient<ContestEditPage>();
        builder.Services.AddSingleton<IDialogs, ShellDialogs>();
        builder.Services.AddTransient<MyWorkouts.PlanCopies>();
        builder.Services.AddTransient<Contests.WorkoutShare>();
        builder.Services.AddSingleton<ManagementAccess>();
        builder.Services.AddSingleton<AccountSwitchWatcher>();
        builder.Services.AddSingleton<AdminSelection>();
        builder.Services.AddSingleton<HistorySelection>();
        builder.Services.AddTransient<SameWorkoutViewModel>();
        builder.Services.AddTransient<SameWorkoutPage>();
        builder.Services.AddTransient<PersonalBestsViewModel>();
        builder.Services.AddTransient<PersonalBestsPage>();
        builder.Services.AddTransient<AccountSecurityViewModel>();
        builder.Services.AddTransient<AccountSecurityPage>();
        builder.Services.AddTransient<Events.GlobalEventsViewModel>();
        builder.Services.AddTransient<Events.GlobalEventsPage>();
        builder.Services.AddTransient<PlatformViewModel>();
        builder.Services.AddTransient<BackupSettingsViewModel>();
        builder.Services.AddTransient<BackupSettingsPage>();
        builder.Services.AddTransient<PlatformPage>();
        builder.Services.AddTransient<BoxAdminViewModel>();
        builder.Services.AddTransient<BoxAdminPage>();
        builder.Services.AddTransient<BoxDataPage>();
        builder.Services.AddTransient<WodPlannerViewModel>();
        builder.Services.AddTransient<WodPlannerPage>();
        builder.Services.AddTransient<WodEditViewModel>();
        builder.Services.AddTransient<WodEditPage>();
        builder.Services.AddTransient<ChallengesAdminViewModel>();
        builder.Services.AddTransient<ChallengesAdminPage>();
        builder.Services.AddTransient<ChallengeEditViewModel>();
        builder.Services.AddTransient<ChallengeEditPage>();
        builder.Services.AddTransient<AnnouncementsAdminViewModel>();
        builder.Services.AddTransient<AnnouncementsAdminPage>();
        builder.Services.AddTransient<BoxStatsViewModel>();
        builder.Services.AddTransient<BoxStatsPage>();
        builder.Services.AddTransient<AthleteHistoryViewModel>();
        builder.Services.AddTransient<AthleteHistoryPage>();
        builder.Services.AddSingleton<ErgApp.App.Plans.TrainingPlanSelection>();
        builder.Services.AddTransient<ErgApp.App.Plans.TrainingPlansViewModel>();
        builder.Services.AddTransient<ErgApp.App.Plans.TrainingPlansPage>();
        builder.Services.AddTransient<ErgApp.App.Plans.TrainingPlanViewModel>();
        builder.Services.AddTransient<ErgApp.App.Plans.TrainingPlanPage>();
        builder.Services.AddTransient<ReviewViewModel>();
        builder.Services.AddTransient<ReviewPage>();
        builder.Services.AddTransient<BoxResultsViewModel>();
        builder.Services.AddTransient<BoxResultsPage>();
        builder.Services.AddTransient<MembersViewModel>();
        builder.Services.AddTransient<MembersPage>();
        builder.Services.AddTransient<LiveControlViewModel>();
        builder.Services.AddTransient<LiveControlPage>();
        builder.Services.AddSingleton<NoticeSettings>();
        builder.Services.AddSingleton<INoticeSettings>(provider => provider.GetRequiredService<NoticeSettings>());
        builder.Services.AddSingleton<ErgApp.Application.Cloud.IPushPreferences>(provider => provider.GetRequiredService<NoticeSettings>());
#if ANDROID
        builder.Services.AddSingleton<ILocalNotifier, Platforms.Android.AndroidLocalNotifier>();
        builder.Services.AddSingleton<ErgApp.Application.Cloud.IPushTokens, Platforms.Android.FirebasePushTokens>();
#else
        builder.Services.AddSingleton<ILocalNotifier, NoLocalNotifier>();
        builder.Services.AddSingleton<ErgApp.Application.Cloud.IPushTokens, ErgApp.Application.Cloud.NoPushTokens>();
#endif
        builder.Services.AddSingleton<NoticeWatcher>();
        builder.Services.AddTransient<NoticesViewModel>();
        builder.Services.AddTransient<NoticesPage>();
        builder.Services.AddTransient<ErgTestViewModel>();
        builder.Services.AddTransient<ErgTestPage>();
        builder.Services.AddSingleton<INavigator, ShellNavigator>();
        builder.Services.AddSingleton(Vibration.Default);
        builder.Services.AddSingleton(DeviceDisplay.Current);
        builder.Services.AddSingleton(AppInfo.Current);
        builder.Services.AddSingleton<IWorkoutFeedback, DeviceWorkoutFeedback>();
        builder.Services.AddSingleton<WorkoutViewModel>();
        builder.Services.AddTransient<WorkoutEditorPage>();
        builder.Services.AddTransient<WorkoutMachinesPage>();
        builder.Services.AddTransient<LiveWorkoutPage>();
        builder.Services.AddTransient<WorkoutSummaryPage>();
        builder.Services.AddSingleton<FreeWorkoutViewModel>();
        builder.Services.AddTransient<FreeWorkoutPage>();
        builder.Services.AddTransient<MyWorkoutsViewModel>();
        builder.Services.AddTransient<MyWorkoutsPage>();
        builder.Services.AddTransient<HomeViewModel>();
        builder.Services.AddTransient<HomePage>();
        builder.Services.AddTransient<HistoryCalendarViewModel>();
        builder.Services.AddTransient<HistoryViewModel>();
        builder.Services.AddTransient<HistoryPage>();
        builder.Services.AddSingleton(Preferences.Default);
        builder.Services.AddSingleton<IThemeSettings, ThemeSettings>();
        builder.Services.AddSingleton<ILanguageSettings, LanguageSettings>();
        builder.Services.AddSingleton<IStartSettings, StartSettings>();
        builder.Services.AddSingleton<IVoiceSettings, VoiceSettings>();
        builder.Services.AddSingleton<ISpeech>(new DeviceSpeech(TextToSpeech.Default));
        builder.Services.AddSingleton<WorkoutVoice>();
        builder.Services.AddSingleton<ILiveViewSettings, LiveViewSettings>();
        builder.Services.AddSingleton<IPowerSettings, PowerSettings>();
        builder.Services.AddSingleton<IBatteryOptimization, BatteryOptimization>();
        builder.Services.AddSingleton<IWorkoutKeepAlive, WorkoutKeepAlive>();
        builder.Services.AddTransient<SettingsViewModel>();
        builder.Services.AddTransient<SettingsPage>();
        builder.Services.AddTransient<YourDataPage>();
        builder.Services.AddTransient<LiveFiguresViewModel>();
        builder.Services.AddTransient<LiveFiguresPage>();
        builder.Services.AddSingleton<IBrowser>(_ => Browser.Default);
        builder.Services.AddTransient<ErgApp.App.Logbook.LogbookViewModel>();
        builder.Services.AddTransient<ErgApp.App.Logbook.LogbookPage>();
        builder.Services.AddTransient<HeartRateMonitorPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }

    private static DiagnosticLog StartDiagnosticLog()
    {
        const string category = "ErgApp.App";
        DiagnosticLog log = new(new DiagnosticLogOptions(Path.Combine(FileSystem.AppDataDirectory, "diagnostic.log")), TimeProvider.System);
        log.Write(
            LogLevel.Information,
            category,
            $"Splitbox {AppInfo.Current.VersionString} ({AppInfo.Current.BuildString}) on {DeviceInfo.Current.Platform} {DeviceInfo.Current.VersionString}, {DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}",
            null);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            log.Write(LogLevel.Critical, category, "Unhandled exception; the app is closing.", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
            log.Write(LogLevel.Error, category, "Unobserved task exception.", args.Exception);
        return log;
    }
}
