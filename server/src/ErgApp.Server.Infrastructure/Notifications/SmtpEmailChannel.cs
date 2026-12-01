using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Notifications;
using ErgApp.Server.Domain.Notifications;

using MailKit.Net.Smtp;
using MailKit.Security;

using Microsoft.Extensions.Options;

using MimeKit;

namespace ErgApp.Server.Infrastructure.Notifications;

/// <summary>Email through any SMTP server (the provider's, a transactional service, a test inbox). Plain text only.</summary>
internal sealed class SmtpEmailChannel(IOptions<EmailOptions> options) : INotificationChannel
{
    public string Name => "email";

    public bool CanReach(Notification notification)
        => notification is not null && MailboxAddress.TryParse(notification.Recipient, out _);

    public async Task SendAsync(Notification notification, NotificationMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(message);
        EmailOptions settings = options.Value;

        using MimeMessage email = new();
        email.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress!));
        email.To.Add(MailboxAddress.Parse(notification.Recipient));
        email.Subject = message.Subject;
        email.Headers.Add("Auto-Submitted", "auto-generated");
        email.Body = new TextPart("plain") { Text = message.Body };

        using SmtpClient client = new() { Timeout = (int)settings.Timeout.TotalMilliseconds };
        SecureSocketOptions security = settings.Security switch
        {
            EmailSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
            EmailSecurity.None => SecureSocketOptions.None,
            _ => SecureSocketOptions.StartTls,
        };
        await client.ConnectAsync(settings.Host!, settings.Port, security, cancellationToken);
        string? password = Password(settings);
        if (!string.IsNullOrEmpty(settings.Username))
        {
            await client.AuthenticateAsync(settings.Username, password ?? string.Empty, cancellationToken);
        }

        await client.SendAsync(email, cancellationToken);
        await client.DisconnectAsync(quit: true, cancellationToken);
    }

    private static string? Password(EmailOptions settings)
        => !string.IsNullOrEmpty(settings.Password) || string.IsNullOrWhiteSpace(settings.PasswordFile)
            ? settings.Password
            : File.ReadAllText(settings.PasswordFile).TrimEnd('\r', '\n');
}
