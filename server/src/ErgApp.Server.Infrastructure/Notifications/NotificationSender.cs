using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Notifications;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Infrastructure.Notifications;

/// <summary>Wakes the sender at once; several wakes in a row count as one.</summary>
internal sealed class NotificationSignal : INotificationSignal, IDisposable
{
    private readonly SemaphoreSlim _wake = new(0, 1);

    public void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // Already awake.
        }
    }

    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => _wake.WaitAsync(timeout, cancellationToken);

    public void Dispose() => _wake.Dispose();
}

/// <summary>
/// Runs in the background for as long as the server does: sends whatever is due, then waits for a wake or the next
/// round. A failing round is logged and the next one tries again; it never brings the server down.
/// </summary>
internal sealed partial class NotificationSender(
    IServiceScopeFactory scopes,
    NotificationSignal signal,
    IEnumerable<INotificationChannel> channels,
    IOptions<NotificationOptions> options,
    ILogger<NotificationSender> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!channels.Any())
        {
            LogNoChannel();
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                int handled;
                do
                {
                    await using AsyncServiceScope scope = scopes.CreateAsyncScope();
                    handled = await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().DispatchDueAsync(stoppingToken);
                }
                while (handled > 0 && !stoppingToken.IsCancellationRequested);

                await signal.WaitAsync(options.Value.PollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                LogRoundFailed(exception);
                await Task.Delay(options.Value.PollInterval, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No channel can send notifications, so codes and notices are discarded. Set Email:Enabled and the SMTP server.")]
    private partial void LogNoChannel();

    [LoggerMessage(Level = LogLevel.Error, Message = "A round of sending notifications failed; the next one will try again.")]
    private partial void LogRoundFailed(Exception exception);
}
