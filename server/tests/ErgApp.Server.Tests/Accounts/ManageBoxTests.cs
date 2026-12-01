using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Tests.Accounts;

public sealed class ManageBoxTests
{
    [Fact]
    public async Task EveryMember_SeesTheBoxAndItsMembers_ButOnlyAdminsSeeEmails()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Caller admin, Caller athlete) = await BoxWithAthleteAsync(harness);

        BoxView box = (await Manage(harness, manage => manage.DetailsAsync(athlete, boxId, CancellationToken.None))).Value!;
        IReadOnlyList<MemberView> seenByAthlete = (await Manage(harness, manage => manage.MembersAsync(athlete, boxId, CancellationToken.None))).Value!;
        IReadOnlyList<MemberView> seenByAdmin = (await Manage(harness, manage => manage.MembersAsync(admin, boxId, CancellationToken.None))).Value!;

        Assert.Equal((BoxRole.Athlete, 2), (box.MyRole, box.MemberCount));
        Assert.All(seenByAthlete, member => Assert.Null(member.Email));
        Assert.Equal(["admin@box.com", "ana@box.com"], seenByAdmin.Select(member => member.Email));
    }

    [Fact]
    public async Task SomeoneFromAnotherBox_DoesNotEvenSeeIt()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, _, _) = await BoxWithAthleteAsync(harness);
        await harness.BoxWithAdminAsync("Otro box", "otro@box.com");
        Caller stranger = await harness.SignedInCallerAsync("otro@box.com");

        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.DetailsAsync(stranger, boxId, CancellationToken.None))).Error);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.MembersAsync(stranger, boxId, CancellationToken.None))).Error);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.RenameAsync(stranger, boxId, "Mío", CancellationToken.None))).Error);
    }

    [Fact]
    public async Task OnlyAnAdmin_RenamesTheBoxAndChangesRoles()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Caller admin, Caller athlete) = await BoxWithAthleteAsync(harness);

        Assert.Equal(AccountError.Forbidden, (await Manage(harness, manage => manage.RenameAsync(athlete, boxId, "Mío", CancellationToken.None))).Error);
        Assert.Equal(AccountError.Forbidden, (await Manage(harness, manage => manage.ChangeRoleAsync(athlete, boxId, athlete.UserId, BoxRole.Admin, CancellationToken.None))).Error);
        Assert.True((await Manage(harness, manage => manage.RenameAsync(admin, boxId, "Box Thre3ways Girona", CancellationToken.None))).Succeeded);
        Assert.True((await Manage(harness, manage => manage.ChangeRoleAsync(admin, boxId, athlete.UserId, BoxRole.Coach, CancellationToken.None))).Succeeded);

        BoxView box = (await Manage(harness, manage => manage.DetailsAsync(athlete, boxId, CancellationToken.None))).Value!;
        Assert.Equal(("Box Thre3ways Girona", BoxRole.Coach), (box.Name, box.MyRole));
    }

    [Fact]
    public async Task TheLastAdmin_CannotStepDownOrLeave_UntilThereIsAnother()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Caller admin, Caller athlete) = await BoxWithAthleteAsync(harness);

        Assert.Equal(AccountError.LastAdmin, (await Manage(harness, manage => manage.ChangeRoleAsync(admin, boxId, admin.UserId, BoxRole.Coach, CancellationToken.None))).Error);
        Assert.Equal(AccountError.LastAdmin, (await Manage(harness, manage => manage.RemoveAsync(admin, boxId, admin.UserId, CancellationToken.None))).Error);

        await Manage(harness, manage => manage.ChangeRoleAsync(admin, boxId, athlete.UserId, BoxRole.Admin, CancellationToken.None));

        Assert.True((await Manage(harness, manage => manage.RemoveAsync(admin, boxId, admin.UserId, CancellationToken.None))).Succeeded);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.DetailsAsync(admin, boxId, CancellationToken.None))).Error);
    }

    [Fact]
    public async Task AnAthlete_CanLeaveButCannotRemoveOthers()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Caller admin, Caller athlete) = await BoxWithAthleteAsync(harness);

        Assert.Equal(AccountError.Forbidden, (await Manage(harness, manage => manage.RemoveAsync(athlete, boxId, admin.UserId, CancellationToken.None))).Error);
        Assert.True((await Manage(harness, manage => manage.RemoveAsync(athlete, boxId, athlete.UserId, CancellationToken.None))).Succeeded);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.MembersAsync(athlete, boxId, CancellationToken.None))).Error);
        Assert.True((await harness.SignInAsync("ana@box.com", AccountsHarness.GoodPassword)).Succeeded);
    }

    [Fact]
    public async Task AnAdmin_RemovesAMember_AndSomeoneNotInTheBoxIsNotFound()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Caller admin, Caller athlete) = await BoxWithAthleteAsync(harness);

        Assert.True((await Manage(harness, manage => manage.RemoveAsync(admin, boxId, athlete.UserId, CancellationToken.None))).Succeeded);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.RemoveAsync(admin, boxId, athlete.UserId, CancellationToken.None))).Error);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.ChangeRoleAsync(admin, boxId, Guid.NewGuid(), BoxRole.Coach, CancellationToken.None))).Error);
    }

    [Fact]
    public async Task WithATemporaryPassword_NothingInTheBoxCanBeUsedYet()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, _) = await harness.BoxWithAdminAsync();
        Caller admin = await harness.SignedInCallerAsync("admin@box.com");
        CreatedAccount ana = (await harness.RunAsync<CreateBoxAccount, Outcome<CreatedAccount>>(create => create.ExecuteAsync(admin, boxId, "ana@box.com", "Ana", BoxRole.Athlete, CancellationToken.None))).Value!;
        Caller anaFirstTime = await harness.SignedInCallerAsync("ana@box.com", ana.TemporaryPassword!);

        Assert.Equal(AccountError.MustChangePassword, (await Manage(harness, manage => manage.MembersAsync(anaFirstTime, boxId, CancellationToken.None))).Error);
    }

    private static async Task<(Guid BoxId, Caller Admin, Caller Athlete)> BoxWithAthleteAsync(AccountsHarness harness)
    {
        (Guid boxId, _) = await harness.BoxWithAdminAsync();
        Caller admin = await harness.SignedInCallerAsync("admin@box.com");
        CreatedAccount ana = (await harness.RunAsync<CreateBoxAccount, Outcome<CreatedAccount>>(create => create.ExecuteAsync(admin, boxId, "ana@box.com", "Ana", BoxRole.Athlete, CancellationToken.None))).Value!;
        Caller athlete = await harness.FirstSignInAsync("ana@box.com", ana.TemporaryPassword!);
        return (boxId, admin, athlete);
    }

    private static Task<T> Manage<T>(AccountsHarness harness, Func<ManageBox, Task<T>> action) => harness.RunAsync(action);
}
