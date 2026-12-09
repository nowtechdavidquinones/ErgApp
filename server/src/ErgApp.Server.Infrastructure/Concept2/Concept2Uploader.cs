using ErgApp.Server.Application.Concept2;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Infrastructure.Concept2;

/// <summary>Runs the Logbook uploads every so often; a failing round is logged and the next goes on.</summary>
internal sealed partial class Concept2Uploader(IServiceScopeFactory scopes, IOptions<Concept2Options> options, TimeProvider timeProvider, ILogger<Concept2Uploader> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsEnabled)
        {
            LogOff();
            return;
        }

        using PeriodicTimer timer = new(options.Value.PollInterval, timeProvider);
        try
        {
            do
            {
                try
                {
                    await using AsyncServiceScope scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<Concept2Uploads>().RunOnceAsync(stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogRoundFailed(exception);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The Concept2 Logbook is off: set Concept2:ClientId and Concept2:ClientSecret to turn it on.")]
    private partial void LogOff();

    [LoggerMessage(Level = LogLevel.Error, Message = "A round of Concept2 Logbook uploads failed; it is tried again.")]
    private partial void LogRoundFailed(Exception exception);
}
