using ErgApp.Server.Domain.Notifications;

namespace ErgApp.Server.Domain.Tests;

public sealed class NotificationTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ANewNotification_IsDueAtOnce_AndAClaimHidesItUntilTheClaimEnds()
    {
        Notification notification = Notification.Create(Guid.NewGuid(), "ana@box.com", "kind", "es", "{}", s_now);

        Assert.True(notification.IsDue(s_now));
        notification.Claim(s_now.AddMinutes(2));
        Assert.False(notification.IsDue(s_now.AddMinutes(1)));
        Assert.True(notification.IsDue(s_now.AddMinutes(2)));
        Assert.Equal(1, notification.Version);
    }

    [Fact]
    public void OnceSent_ItsContentIsErased()
    {
        Notification notification = Notification.Create(Guid.NewGuid(), "ana@box.com", "kind", "es", """{"code":"12345678"}""", s_now);

        notification.Sent(s_now);

        Assert.Equal((NotificationStatus.Sent, null, 1), (notification.Status, notification.Data, notification.Attempts));
        Assert.False(notification.IsDue(s_now.AddHours(1)));
    }

    [Fact]
    public void AFailure_IsRetriedLater_AndGivenUpAfterTheLastAttempt_ErasingItsContent()
    {
        Notification notification = Notification.Create(Guid.NewGuid(), "ana@box.com", "kind", "es", "{}", s_now);

        notification.Failed(s_now, "smtp down", maximumAttempts: 2, retryAfter: TimeSpan.FromMinutes(1));
        Assert.Equal(NotificationStatus.Pending, notification.Status);
        Assert.False(notification.IsDue(s_now.AddSeconds(30)));
        Assert.True(notification.IsDue(s_now.AddMinutes(1)));

        notification.Failed(s_now.AddMinutes(1), "smtp down", maximumAttempts: 2, retryAfter: TimeSpan.FromMinutes(4));
        Assert.Equal((NotificationStatus.Failed, null, "smtp down"), (notification.Status, notification.Data, notification.LastError));
    }

    [Fact]
    public void ANotificationThatWouldArriveExpired_IsNotRetried()
    {
        Notification notification = Notification.Create(Guid.NewGuid(), "ana@box.com", "kind", "es", "{}", s_now, expiresAt: s_now.AddMinutes(15));

        notification.Failed(s_now, "smtp down", maximumAttempts: 5, retryAfter: TimeSpan.FromMinutes(16));

        Assert.Equal(NotificationStatus.Failed, notification.Status);
    }

    [Fact]
    public void Discarded_ErasesItsContent()
    {
        Notification notification = Notification.Create(Guid.NewGuid(), "ana@box.com", "kind", "es", "{}", s_now);

        notification.Discard("expired");

        Assert.Equal((NotificationStatus.Discarded, null), (notification.Status, notification.Data));
    }
}
