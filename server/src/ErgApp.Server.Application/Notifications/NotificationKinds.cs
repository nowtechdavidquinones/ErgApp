namespace ErgApp.Server.Application.Notifications;

/// <summary>What a notification is about; each kind has its own texts in <see cref="NotificationTexts"/>.</summary>
public static class NotificationKinds
{
    public const string PasswordResetCode = "password_reset_code";
    public const string PasswordChanged = "password_changed";
}
