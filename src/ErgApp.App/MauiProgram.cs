using ErgApp.App.Composition;
using ErgApp.App.ErgTest;
using ErgApp.App.History;
using ErgApp.App.Home;
using ErgApp.App.Navigation;
using ErgApp.App.Settings;
using ErgApp.App.Workout;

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
            });

        builder.Services.AddErgBluetooth();
        builder.Services.AddErgWorkouts();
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
        builder.Services.AddTransient<HomeViewModel>();
        builder.Services.AddTransient<HomePage>();
        builder.Services.AddTransient<HistoryViewModel>();
        builder.Services.AddTransient<HistoryPage>();
        builder.Services.AddSingleton(Preferences.Default);
        builder.Services.AddSingleton<IThemeSettings, ThemeSettings>();
        builder.Services.AddSingleton<ILanguageSettings, LanguageSettings>();
        builder.Services.AddTransient<SettingsViewModel>();
        builder.Services.AddTransient<SettingsPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
