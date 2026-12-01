using System.Text.Json;

using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Notifications;

namespace ErgApp.Server.Application.Notifications;

/// <summary>
/// Queues a notification in the same unit of work as the change that causes it (the outbox): it is saved, or not, with
/// that change, and sent afterwards whatever the channel. The use case calls <see cref="Wake"/> after saving.
/// </summary>
public sealed class Notifier(IAccountStore store, INotificationSignal signal, TimeProvider timeProvider)
{
    public void Queue(UserAccount user, string kind, string? language, IReadOnlyDictionary<string, string> values, DateTimeOffset? expiresAt = null)
    {
        ArgumentNullException.ThrowIfNull(user);
        store.Add(Notification.Create(
            user.Id,
            user.Email.Value,
            kind,
            NotificationTexts.LanguageFor(language),
            JsonSerializer.Serialize(values),
            timeProvider.GetUtcNow(),
            expiresAt));
    }

    public void Wake() => signal.Wake();

    internal static IReadOnlyDictionary<string, string> Read(string? data)
        => string.IsNullOrEmpty(data) ? new Dictionary<string, string>() : JsonSerializer.Deserialize<Dictionary<string, string>>(data) ?? [];
}
