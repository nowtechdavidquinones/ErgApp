using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Domain.Tests;

public sealed class MembershipTests
{
    [Theory]
    [InlineData(BoxRole.Athlete, BoxRole.Athlete, true)]
    [InlineData(BoxRole.Athlete, BoxRole.Coach, false)]
    [InlineData(BoxRole.Coach, BoxRole.Coach, true)]
    [InlineData(BoxRole.Coach, BoxRole.Admin, false)]
    [InlineData(BoxRole.Admin, BoxRole.Coach, true)]
    public void CanAtLeast_FollowsTheOrderOfTheRoles(BoxRole role, BoxRole needed, bool expected)
    {
        Membership membership = Membership.Join(Guid.NewGuid(), Guid.NewGuid(), role, DateTimeOffset.UnixEpoch);

        Assert.Equal(expected, membership.CanAtLeast(needed));
    }

    [Fact]
    public void Join_WithAnUnknownRole_Fails()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Membership.Join(Guid.NewGuid(), Guid.NewGuid(), (BoxRole)9, DateTimeOffset.UnixEpoch));
    }
}
