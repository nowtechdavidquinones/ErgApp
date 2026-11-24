using ErgApp.App.Composition;
using ErgApp.App.ErgTest;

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
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        builder.Services.AddErgBluetooth();
        builder.Services.AddErgWorkouts();
        builder.Services.AddTransient<ErgTestViewModel>();
        builder.Services.AddTransient<ErgTestPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
