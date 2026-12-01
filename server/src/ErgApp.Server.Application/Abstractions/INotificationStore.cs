using ErgApp.Server.Domain.Notifications;

namespace ErgApp.Server.Application.Abstractions;

/// <summary>The outbox as the sender sees it.</summary>
public interface INotificationStore
{
    /// <summary>Notifications waiting to be sent, at most that many; the caller checks which are due.</summary>
    Task<IReadOnlyList<Notification>> PendingAsync(int take, CancellationToken cancellationToken);

    /// <summary>Saves a claim; false when another sender changed it first.</summary>
    Task<bool> TrySaveClaimAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Wakes the sender as soon as something has been queued, instead of waiting for its next round.</summary>
public interface INotificationSignal
{
    void Wake();
}

/// <summary>
/// A way to reach a person: email today, push or a messaging app tomorrow. Adding one is adding a class; the use cases
/// that queue notifications do not change.
/// </summary>
public interface INotificationChannel
{
    string Name { get; }

    bool CanReach(Notification notification);

    Task SendAsync(Notification notification, Notifications.NotificationMessage message, CancellationToken cancellationToken);
}
