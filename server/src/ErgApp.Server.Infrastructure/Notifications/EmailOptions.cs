namespace ErgApp.Server.Infrastructure.Notifications;

public sealed class EmailOptions
{
    public const string Section = "Email";

    /// <summary>Off by default: with it off, nothing is sent by email.</summary>
    public bool Enabled { get; set; }

    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    public EmailSecurity Security { get; set; } = EmailSecurity.StartTls;

    /// <summary>Only for a mail server on the same machine or network (a test inbox): sending without encryption.</summary>
    public bool AllowUnencrypted { get; set; }

    public string? Username { get; set; }

    public string? Password { get; set; }

    /// <summary>A file with the password (Docker secret, systemd credential), so it is never in the configuration.</summary>
    public string? PasswordFile { get; set; }

    public string? FromAddress { get; set; }

    public string FromName { get; set; } = "Thre3ways";

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
}

public enum EmailSecurity
{
    /// <summary>Plain connection upgraded to TLS before anything is sent (port 587); refused if the server cannot.</summary>
    StartTls,

    /// <summary>TLS from the first byte (port 465).</summary>
    SslOnConnect,

    /// <summary>No encryption: only with <see cref="EmailOptions.AllowUnencrypted"/>.</summary>
    None,
}
