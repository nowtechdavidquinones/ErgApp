using ErgApp.Server.Application.Push;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ErgApp.Server.Infrastructure.Push;

/// <summary>
/// Sends the queued pushes in the background, a batch at a time. A failing batch is logged and the next goes on; it
/// never brings the server down.
/// </summary>
internal sealed partial class PushSender(PushQueue queue, IServiceScopeFactory scopes, ILogger<PushSender> logger) : BackgroundService
{
    private const int BatchSize = 50;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!queue.IsOn)
        {
            LogOff();
            return;
        }

        try
        {
            while (await queue.Reader.WaitToReadAsync(stoppingToken))
            {
                List<NoticePush> batch = [];
                while (batch.Count < BatchSize && queue.Reader.TryRead(out NoticePush? notice))
                {
                    batch.Add(notice);
                }

                try
                {
                    await using AsyncServiceScope scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<PushDispatcher>().DeliverAsync(batch, stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogBatchFailed(exception, batch.Count);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Pushes are off: set Push:ServiceAccountFile or Push:ServiceAccountBase64 with the Firebase service account to turn them on.")]
    private partial void LogOff();

    [LoggerMessage(Level = LogLevel.Error, Message = "A batch of {Count} pushes failed; the notices are still in the inboxes.")]
    private partial void LogBatchFailed(Exception exception, int count);
}
