using ErgApp.Server.Application.Setup;
using ErgApp.Server.Infrastructure.Persistence;

namespace ErgApp.Server.Api.Hosting;

/// <summary>What happens before the server takes requests: the database up to date, then what the configuration asks to exist.</summary>
internal static partial class StartupTasks
{
    public static async Task RunAsync(IServiceProvider services, TextWriter console, CancellationToken cancellationToken)
    {
        ILogger logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(StartupTasks));
        LogStarting(logger, ServerVersion.Current);
        await DatabaseInitializer.InitializeAsync(services, cancellationToken);
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        InitialSetupReport report = await scope.ServiceProvider.GetRequiredService<InitialSetup>().RunAsync(cancellationToken);
        foreach (string line in report.Done)
        {
            LogSetup(logger, line);
        }

        // Temporary passwords never go to the log; they are written once to the console of whoever starts the server,
        // and stop working at the first sign-in, when they must be changed.
        foreach (GeneratedPassword generated in report.GeneratedPasswords)
        {
            await console.WriteLineAsync($"Temporary password for {generated.Email}, shown only now: {generated.Password} (it must be changed at the first sign-in).");
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Splitbox server {Version} starting")]
    private static partial void LogStarting(ILogger logger, string version);

    [LoggerMessage(Level = LogLevel.Information, Message = "Initial setup: {Done}")]
    private static partial void LogSetup(ILogger logger, string done);
}
