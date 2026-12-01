namespace ErgApp.Server.Application.Notifications;

public sealed class NotificationOptions
{
    public const string Section = "Notifications";

    /// <summary>How often the sender looks for notifications when nothing has woken it.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Tries before giving up; between tries it waits 1, 4, 16 minutes and then an hour.</summary>
    public int MaximumAttempts { get; set; } = 5;

    public int BatchSize { get; set; } = 20;

    /// <summary>How long a sender holds a notification it has taken.</summary>
    public TimeSpan ClaimFor { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>The product name in the messages.</summary>
    public string ProductName { get; set; } = "Thre3ways";
}
