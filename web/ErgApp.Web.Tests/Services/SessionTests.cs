using ErgApp.Contracts.V1.Accounts;
using ErgApp.Web.Services;

namespace ErgApp.Web.Tests.Services;

public sealed class SessionTests
{
    private static BoxMembershipResponse Box(string name, bool manage = false, bool coach = false, bool suspended = false, bool boxSuspended = false, bool pending = false)
        => new(Guid.NewGuid(), name, manage, coach, suspended, boxSuspended, pending);

    [Fact]
    public void OnlyBoxesWhereTheyCoachOrManage_InUse_AreThePanels()
    {
        Session session = new();
        session.Start(new WebSessionResponse("t", DateTimeOffset.UtcNow.AddMinutes(15), false));
        session.Know(new AccountResponse(Guid.NewGuid(), "a@b.com", "A", false, false,
        [
            Box("Atleta", manage: false, coach: false),
            Box("Suspendido", coach: true, suspended: true),
            Box("Box parado", coach: true, boxSuspended: true),
            Box("Pendiente", coach: true, pending: true),
            Box("Coach", coach: true),
            Box("Gestor", manage: true),
        ]));

        Assert.Equal(["Coach", "Gestor"], session.StaffBoxes.Select(box => box.Name));
        Assert.Equal(("Coach", true, false), (session.Box!.Name, session.CanCoach, session.CanManage));
        session.Choose(session.StaffBoxes[1].BoxId);
        Assert.Equal(("Gestor", true, true), (session.Box!.Name, session.CanCoach, session.CanManage));
        Assert.Equal("wods", session.Home);
    }

    [Fact]
    public void APlatformAdminWithoutABox_StartsOnThePlatform_AndATemporaryPasswordComesFirst()
    {
        Session admin = new();
        admin.Start(new WebSessionResponse("t", DateTimeOffset.UtcNow.AddMinutes(15), false));
        admin.Know(new AccountResponse(Guid.NewGuid(), "admin@splitbox.com", "Admin", false, true, []));
        Session temporary = new();
        temporary.Start(new WebSessionResponse("t", DateTimeOffset.UtcNow.AddMinutes(15), true));

        Assert.Equal("platform", admin.Home);
        Assert.Equal("password", temporary.Home);
    }

    [Fact]
    public void SigningOut_ForgetsEverything()
    {
        Session session = new();
        session.Start(new WebSessionResponse("t", DateTimeOffset.UtcNow.AddMinutes(15), false));
        session.Know(new AccountResponse(Guid.NewGuid(), "a@b.com", "A", false, false, [Box("Coach", coach: true)]));

        session.End();

        Assert.Equal((false, null, null), (session.IsSignedIn, session.Account, session.Box));
    }
}
