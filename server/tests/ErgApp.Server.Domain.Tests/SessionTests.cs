using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Domain.Tests;

public sealed class SessionTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly SessionLifetime s_lifetime = new(TimeSpan.FromDays(30), TimeSpan.FromDays(180));

    [Fact]
    public void Refresh_WithTheCurrentToken_HandsOutTheNextOne()
    {
        Session session = Session.Start(Guid.NewGuid(), "Pixel 8", "first", s_now, s_lifetime);

        RefreshOutcome outcome = session.Refresh("first", "second", s_now.AddMinutes(10), s_lifetime);

        Assert.Equal(RefreshOutcome.Renewed, outcome);
        Assert.Equal("second", session.RefreshTokenHash);
        Assert.True(session.IsActive(s_now.AddMinutes(10)));
    }

    [Fact]
    public void Refresh_WithAnAlreadyUsedToken_EndsTheSession()
    {
        Session session = Session.Start(Guid.NewGuid(), "Pixel 8", "first", s_now, s_lifetime);
        session.Refresh("first", "second", s_now.AddMinutes(10), s_lifetime);

        RefreshOutcome outcome = session.Refresh("first", "third", s_now.AddMinutes(20), s_lifetime);

        Assert.Equal(RefreshOutcome.ReuseDetected, outcome);
        Assert.False(session.IsActive(s_now.AddMinutes(20)));
        Assert.Equal(RefreshOutcome.Rejected, session.Refresh("second", "fourth", s_now.AddMinutes(21), s_lifetime));
    }

    [Fact]
    public void Refresh_WithAnUnknownToken_IsRejectedAndChangesNothing()
    {
        Session session = Session.Start(Guid.NewGuid(), "Pixel 8", "first", s_now, s_lifetime);

        Assert.Equal(RefreshOutcome.Rejected, session.Refresh("forged", "second", s_now, s_lifetime));
        Assert.Equal("first", session.RefreshTokenHash);
        Assert.True(session.IsActive(s_now));
    }

    [Fact]
    public void ASessionNotUsedForItsIdleTime_Expires()
    {
        Session session = Session.Start(Guid.NewGuid(), "Pixel 8", "first", s_now, s_lifetime);

        Assert.False(session.IsActive(s_now.AddDays(30)));
        Assert.Equal(RefreshOutcome.Rejected, session.Refresh("first", "second", s_now.AddDays(31), s_lifetime));
    }

    [Fact]
    public void ASessionUsedEveryDay_StillEndsAtItsAbsoluteLifetime()
    {
        Session session = Session.Start(Guid.NewGuid(), "Pixel 8", "token-0", s_now, s_lifetime);
        for (int day = 1; day <= 179; day++)
        {
            session.Refresh($"token-{day - 1}", $"token-{day}", s_now.AddDays(day), s_lifetime);
        }

        Assert.Equal(s_now.AddDays(180), session.ExpiresAt);
    }

    [Fact]
    public void Start_WithAVeryLongDeviceName_CutsIt()
    {
        Session session = Session.Start(Guid.NewGuid(), new string('x', 300), "first", s_now, s_lifetime);

        Assert.Equal(Session.MaximumDeviceNameLength, session.DeviceName.Length);
    }
}
