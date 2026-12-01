using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Domain.Tests;

public sealed class MembershipTests
{
    [Theory]
    [InlineData(BoxPermissions.None, BoxPermissions.Manage, false)]
    [InlineData(BoxPermissions.Coach, BoxPermissions.Manage, false)]
    [InlineData(BoxPermissions.Manage, BoxPermissions.Coach, false)]
    [InlineData(BoxPermissions.Manage, BoxPermissions.Manage, true)]
    [InlineData(BoxPermissions.All, BoxPermissions.Coach, true)]
    [InlineData(BoxPermissions.Coach, BoxPermissions.None, true)]
    public void Has_ChecksEachPermissionOnItsOwn(BoxPermissions given, BoxPermissions asked, bool expected)
    {
        Assert.Equal(expected, Membership.Join(Guid.NewGuid(), Guid.NewGuid(), given, DateTimeOffset.UnixEpoch).Has(asked));
    }

    [Fact]
    public void ASuspendedManager_DoesNotCountAsAnActiveOne()
    {
        Membership membership = Membership.Join(Guid.NewGuid(), Guid.NewGuid(), BoxPermissions.Manage, DateTimeOffset.UnixEpoch);

        membership.Suspend(DateTimeOffset.UnixEpoch);

        Assert.True(membership.IsSuspended);
        Assert.False(membership.IsActiveManager);
        membership.Reactivate();
        Assert.True(membership.IsActiveManager);
    }

    [Fact]
    public void UnknownPermissions_AreRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Membership.Join(Guid.NewGuid(), Guid.NewGuid(), (BoxPermissions)8, DateTimeOffset.UnixEpoch));
    }
}
