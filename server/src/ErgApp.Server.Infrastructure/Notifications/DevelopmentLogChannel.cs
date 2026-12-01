using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Notifications;
using ErgApp.Server.Domain.Notifications;

using Microsoft.Extensions.Logging;

namespace ErgApp.Server.Infrastructure.Notifications;

/// <summary>
/// Only in development and only when email is off: writes the message to the log, so the flows can be tried without a
/// mail server. Never registered anywhere else, because the log would then hold codes.
/// </summary>
internal sealed partial class DevelopmentLogChannel(ILogger<DevelopmentLogChannel> logger) : INotificationChannel
{
    public string Name => "development-log";

    public bool CanReach(Notification notification) => true;

    public Task SendAsync(Notification notification, NotificationMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(message);
        Log(notification.Recipient, message.Subject, message.Body);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "DEVELOPMENT ONLY, would send to {Recipient}: {Subject}\n{Body}")]
    private partial void Log(string recipient, string subject, string body);
}
