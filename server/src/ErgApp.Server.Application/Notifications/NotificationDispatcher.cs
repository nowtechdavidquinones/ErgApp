using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Notifications;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Application.Notifications;

/// <summary>
/// Sends what is due through every channel that can reach the person. A failure is retried later with growing waits;
/// a notification that is no use any more (an expired code) is discarded instead of arriving late. The log never holds
/// what a message says, only its kind and id.
/// </summary>
public sealed partial class NotificationDispatcher(
    INotificationStore store,
    IEnumerable<INotificationChannel> channels,
    IOptions<NotificationOptions> options,
    TimeProvider timeProvider,
    ILogger<NotificationDispatcher> logger)
{
    private static readonly TimeSpan s_longestWait = TimeSpan.FromHours(1);

    /// <summary>Sends what is due now; returns how many it dealt with.</summary>
    public async Task<int> DispatchDueAsync(CancellationToken cancellationToken)
    {
        NotificationOptions settings = options.Value;
        DateTimeOffset now = timeProvider.GetUtcNow();
        List<Notification> due = [.. (await store.PendingAsync(settings.BatchSize * 5, cancellationToken))
            .Where(notification => notification.IsDue(now))
            .OrderBy(notification => notification.NextAttemptAt)
            .Take(settings.BatchSize)];

        int handled = 0;
        foreach (Notification notification in due)
        {
            notification.Claim(now + settings.ClaimFor);
            if (!await store.TrySaveClaimAsync(cancellationToken))
            {
                continue;
            }

            await DeliverAsync(notification, settings, cancellationToken);
            await store.SaveChangesAsync(cancellationToken);
            handled++;
        }

        return handled;
    }

    private async Task DeliverAsync(Notification notification, NotificationOptions settings, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        if (notification.IsExpired(now))
        {
            notification.Discard("expired before it could be sent");
            LogDiscarded(notification.Kind, notification.Id, "expired");
            return;
        }

        List<INotificationChannel> reaching = [.. channels.Where(channel => channel.CanReach(notification))];
        if (reaching.Count == 0)
        {
            notification.Discard("no channel can reach the person");
            LogDiscarded(notification.Kind, notification.Id, "no channel configured can reach the person");
            return;
        }

        NotificationMessage message = NotificationTexts.Write(notification.Kind, notification.Language, Notifier.Read(notification.Data), settings.ProductName);
        List<string> errors = [];
        foreach (INotificationChannel channel in reaching)
        {
            try
            {
                await channel.SendAsync(notification, message, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                errors.Add($"{channel.Name}: {exception.GetType().Name}: {exception.Message}");
            }
        }

        if (errors.Count < reaching.Count)
        {
            notification.Sent(timeProvider.GetUtcNow());
            LogSent(notification.Kind, notification.Id);
            return;
        }

        TimeSpan wait = TimeSpan.FromMinutes(Math.Min(Math.Pow(4, notification.Attempts), s_longestWait.TotalMinutes));
        notification.Failed(timeProvider.GetUtcNow(), string.Join(" | ", errors), settings.MaximumAttempts, wait);
        LogFailed(notification.Kind, notification.Id, notification.Attempts, notification.Status == NotificationStatus.Failed, string.Join(" | ", errors));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Notification {Kind} {Id} sent.")]
    private partial void LogSent(string kind, Guid id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Notification {Kind} {Id} discarded: {Reason}.")]
    private partial void LogDiscarded(string kind, Guid id, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Notification {Kind} {Id} could not be sent (attempt {Attempts}, given up: {GivenUp}): {Error}")]
    private partial void LogFailed(string kind, Guid id, int attempts, bool givenUp, string error);
}
