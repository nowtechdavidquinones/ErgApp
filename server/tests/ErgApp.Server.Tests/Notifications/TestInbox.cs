using System.Collections.Concurrent;

using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Notifications;
using ErgApp.Server.Domain.Notifications;

namespace ErgApp.Server.Tests.Notifications;

/// <summary>A channel that keeps what it is given, or fails on purpose, in place of a real mail server.</summary>
internal sealed class TestInbox : INotificationChannel
{
    private readonly ConcurrentQueue<Delivered> _messages = new();

    public string Name => "test-inbox";

    public bool Failing { get; set; }

    public IReadOnlyList<Delivered> Messages => [.. _messages];

    public bool CanReach(Notification notification) => true;

    public Task SendAsync(Notification notification, NotificationMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (Failing)
        {
            throw new IOException("The test mail server is down.");
        }

        _messages.Enqueue(new Delivered(notification.Recipient, notification.Kind, notification.Language, message.Subject, message.Body));
        return Task.CompletedTask;
    }

    /// <summary>Waits for the server's background sender to deliver a message to that address.</summary>
    public async Task<Delivered> WaitForAsync(string recipient, string kind)
    {
        for (int attempt = 0; attempt < 100; attempt++)
        {
            Delivered? found = _messages.LastOrDefault(message => message.Recipient == recipient && message.Kind == kind);
            if (found is not null)
            {
                return found;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"No {kind} reached {recipient}.");
    }

    /// <summary>The eight-digit code in a password reset email.</summary>
    public static string CodeIn(Delivered message)
        => new([.. System.Text.RegularExpressions.Regex.Match(message!.Body, @"\d{4} \d{4}").Value.Where(char.IsAsciiDigit)]);
}

internal sealed record Delivered(string Recipient, string Kind, string Language, string Subject, string Body);
