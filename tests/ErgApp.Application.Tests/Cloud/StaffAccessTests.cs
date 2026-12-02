using ErgApp.Application.Cloud;

namespace ErgApp.Application.Tests.Cloud;

public sealed class StaffAccessTests
{
    private static readonly CloudTokens s_tokens = new("access", DateTimeOffset.MaxValue, "refresh", Guid.NewGuid(), MustChangePassword: false);

    [Fact]
    public void AnAthlete_RunsNothing()
    {
        StaffAccess access = StaffAccess.Of(Session([new CloudBox(Guid.NewGuid(), "Box", CanManage: false, IsCoach: false, IsSuspended: false)]));

        Assert.False(access.Any);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ACoachOrAManager_RunsTheBox(bool manages, bool coaches)
    {
        StaffAccess access = StaffAccess.Of(Session([new CloudBox(Guid.NewGuid(), "Box", manages, coaches, IsSuspended: false)]));

        Assert.Equal(new StaffAccess(RunsBox: true, RunsPlatform: false), access);
    }

    [Fact]
    public void WhereTheAccountIsSuspended_ItRunsNothing()
    {
        StaffAccess access = StaffAccess.Of(Session([new CloudBox(Guid.NewGuid(), "Box", CanManage: true, IsCoach: true, IsSuspended: true)]));

        Assert.False(access.Any);
    }

    [Fact]
    public void APlatformAdmin_RunsThePlatform_WithoutABox()
    {
        StaffAccess access = StaffAccess.Of(Session([], platform: true));

        Assert.Equal(new StaffAccess(RunsBox: false, RunsPlatform: true), access);
    }

    [Fact]
    public void SignedOut_OrStillOnATemporaryPassword_ItRunsNothing()
    {
        CloudSession temporary = new(new Uri("https://example.test"), s_tokens with { MustChangePassword = true }, Account: null);

        Assert.Equal(StaffAccess.None, StaffAccess.Of(null));
        Assert.Equal(StaffAccess.None, StaffAccess.Of(temporary));
    }

    private static CloudSession Session(IReadOnlyList<CloudBox> boxes, bool platform = false)
        => new(new Uri("https://example.test"), s_tokens, new CloudAccount(Guid.NewGuid(), "a@example.test", "A", boxes) { IsPlatformAdmin = platform });
}
