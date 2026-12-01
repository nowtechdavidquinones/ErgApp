using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Tests.Accounts;

public sealed class ManageBoxTests
{
    [Fact]
    public async Task EveryMember_SeesTheBoxAndItsMembers_ButOnlyManagersSeeEmails()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Caller manager, Caller athlete) = await BoxWithAthleteAsync(harness);

        BoxView box = (await Manage(harness, manage => manage.DetailsAsync(athlete, boxId, CancellationToken.None))).Value!;
        IReadOnlyList<MemberView> seenByAthlete = (await Manage(harness, manage => manage.MembersAsync(athlete, boxId, CancellationToken.None))).Value!;
        IReadOnlyList<MemberView> seenByManager = (await Manage(harness, manage => manage.MembersAsync(manager, boxId, CancellationToken.None))).Value!;

        Assert.Equal((BoxPermissions.None, 2), (box.MyPermissions, box.MemberCount));
        Assert.All(seenByAthlete, member => Assert.Null(member.Email));
        Assert.Equal(["admin@box.com", "ana@box.com"], seenByManager.Select(member => member.Email));
    }

    [Fact]
    public async Task SomeoneFromAnotherBox_DoesNotEvenSeeIt()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, _, Caller athlete) = await BoxWithAthleteAsync(harness);
        await harness.BoxWithAdminAsync("Otro box", "otro@box.com");
        Caller stranger = await harness.SignedInCallerAsync("otro@box.com");

        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.DetailsAsync(stranger, boxId, CancellationToken.None))).Error);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.MembersAsync(stranger, boxId, CancellationToken.None))).Error);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.RenameAsync(stranger, boxId, "Mío", CancellationToken.None))).Error);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.SuspendAsync(stranger, boxId, athlete.UserId, CancellationToken.None))).Error);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.ResetPasswordAsync(stranger, boxId, athlete.UserId, CancellationToken.None))).Error);
    }

    [Fact]
    public async Task OnlyAManager_RenamesTheBoxAndGivesPermissions_AndNobodyGivesThemselvesMore()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Caller manager, Caller athlete) = await BoxWithAthleteAsync(harness);

        Assert.Equal(AccountError.Forbidden, (await Manage(harness, manage => manage.RenameAsync(athlete, boxId, "Mío", CancellationToken.None))).Error);
        Assert.Equal(AccountError.Forbidden, (await Manage(harness, manage => manage.ChangePermissionsAsync(athlete, boxId, athlete.UserId, BoxPermissions.All, CancellationToken.None))).Error);
        Assert.True((await Manage(harness, manage => manage.RenameAsync(manager, boxId, "Box Thre3ways Girona", CancellationToken.None))).Succeeded);
        Assert.True((await Manage(harness, manage => manage.ChangePermissionsAsync(manager, boxId, athlete.UserId, BoxPermissions.Coach, CancellationToken.None))).Succeeded);

        BoxView box = (await Manage(harness, manage => manage.DetailsAsync(athlete, boxId, CancellationToken.None))).Value!;
        Assert.Equal(("Box Thre3ways Girona", BoxPermissions.Coach), (box.Name, box.MyPermissions));

        // Coaching does not mean managing: the coach still cannot give themselves the manage permission.
        Assert.Equal(AccountError.Forbidden, (await Manage(harness, manage => manage.ChangePermissionsAsync(athlete, boxId, athlete.UserId, BoxPermissions.All, CancellationToken.None))).Error);
        Assert.Equal(AccountError.Forbidden, (await Manage(harness, manage => manage.ChangePermissionsAsync(manager, boxId, athlete.UserId, (BoxPermissions)8, CancellationToken.None))).Error);
    }

    [Fact]
    public async Task TheLastActiveManager_CannotStepDownLeaveOrBeSuspended_UntilThereIsAnother()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Caller manager, Caller athlete) = await BoxWithAthleteAsync(harness);

        Assert.Equal(AccountError.LastManager, (await Manage(harness, manage => manage.ChangePermissionsAsync(manager, boxId, manager.UserId, BoxPermissions.Coach, CancellationToken.None))).Error);
        Assert.Equal(AccountError.LastManager, (await Manage(harness, manage => manage.RemoveAsync(manager, boxId, manager.UserId, CancellationToken.None))).Error);

        await Manage(harness, manage => manage.ChangePermissionsAsync(manager, boxId, athlete.UserId, BoxPermissions.Manage, CancellationToken.None));
        Assert.True((await Manage(harness, manage => manage.SuspendAsync(manager, boxId, athlete.UserId, CancellationToken.None))).Succeeded);

        // A suspended manager does not count: the other one is still the last active manager.
        Assert.Equal(AccountError.LastManager, (await Manage(harness, manage => manage.RemoveAsync(manager, boxId, manager.UserId, CancellationToken.None))).Error);

        await Manage(harness, manage => manage.ReactivateAsync(manager, boxId, athlete.UserId, CancellationToken.None));
        Assert.True((await Manage(harness, manage => manage.RemoveAsync(manager, boxId, manager.UserId, CancellationToken.None))).Succeeded);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.DetailsAsync(manager, boxId, CancellationToken.None))).Error);
    }

    [Fact]
    public async Task ASuspendedMember_CannotUseTheBox_ButKeepsTheirOtherBoxesAndCanLeave()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Caller manager, Caller athlete) = await BoxWithAthleteAsync(harness);
        (Guid otherBox, _) = await harness.BoxWithAdminAsync("Otro box", "otro@box.com");
        Caller otherManager = await harness.SignedInCallerAsync("otro@box.com");
        await harness.RunAsync<CreateBoxAccount, Outcome<CreatedAccount>>(create => create.ExecuteAsync(otherManager, otherBox, "ana@box.com", null, BoxPermissions.None, CancellationToken.None));

        Assert.Equal(AccountError.Forbidden, (await Manage(harness, manage => manage.SuspendAsync(manager, boxId, manager.UserId, CancellationToken.None))).Error);
        Assert.Equal(AccountError.Forbidden, (await Manage(harness, manage => manage.SuspendAsync(athlete, boxId, manager.UserId, CancellationToken.None))).Error);
        Assert.True((await Manage(harness, manage => manage.SuspendAsync(manager, boxId, athlete.UserId, CancellationToken.None))).Succeeded);

        Assert.Equal(AccountError.SuspendedInBox, (await Manage(harness, manage => manage.DetailsAsync(athlete, boxId, CancellationToken.None))).Error);
        Assert.Equal(AccountError.SuspendedInBox, (await Manage(harness, manage => manage.ReactivateAsync(athlete, boxId, athlete.UserId, CancellationToken.None))).Error);
        Assert.True((await Manage(harness, manage => manage.DetailsAsync(athlete, otherBox, CancellationToken.None))).Succeeded);
        Assert.True((await harness.SignInAsync("ana@box.com", AccountsHarness.GoodPassword)).Succeeded);

        AccountView view = (await harness.RunAsync<MyAccount, Outcome<AccountView>>(account => account.ExecuteAsync(athlete, CancellationToken.None))).Value!;
        Assert.Equal([(boxId, true), (otherBox, false)], view.Boxes.Select(box => (box.BoxId, box.IsSuspended)).OrderByDescending(pair => pair.Item2));

        Assert.True((await Manage(harness, manage => manage.RemoveAsync(athlete, boxId, athlete.UserId, CancellationToken.None))).Succeeded);
    }

    [Fact]
    public async Task AManager_ResetsThePasswordOfSomeoneOnlyInTheirBox_AndTheirSessionsEnd()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Caller manager, Caller athlete) = await BoxWithAthleteAsync(harness);

        Assert.Equal(AccountError.Forbidden, (await Manage(harness, manage => manage.ResetPasswordAsync(athlete, boxId, manager.UserId, CancellationToken.None))).Error);
        Assert.Equal(AccountError.Forbidden, (await Manage(harness, manage => manage.ResetPasswordAsync(manager, boxId, manager.UserId, CancellationToken.None))).Error);

        Outcome<string> reset = await Manage(harness, manage => manage.ResetPasswordAsync(manager, boxId, athlete.UserId, CancellationToken.None));

        Assert.True(reset.Succeeded);
        Assert.Equal(AccountError.InvalidCredentials, (await harness.SignInAsync("ana@box.com", AccountsHarness.GoodPassword)).Error);
        Assert.NotNull((await harness.WithStoreAsync(store => store.FindSessionAsync(athlete.SessionId, CancellationToken.None)))!.RevokedAt);
        Caller again = await harness.FirstSignInAsync("ana@box.com", reset.Value!);
        Assert.True((await Manage(harness, manage => manage.DetailsAsync(again, boxId, CancellationToken.None))).Succeeded);
    }

    [Fact]
    public async Task AManager_CannotResetSomeoneWhoIsAlsoInAnotherBoxOrAPlatformAdmin()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Caller manager, Caller athlete) = await BoxWithAthleteAsync(harness);
        (Guid otherBox, _) = await harness.BoxWithAdminAsync("Otro box", "otro@box.com");
        Caller otherManager = await harness.SignedInCallerAsync("otro@box.com");
        await harness.RunAsync<CreateBoxAccount, Outcome<CreatedAccount>>(create => create.ExecuteAsync(otherManager, otherBox, "ana@box.com", null, BoxPermissions.None, CancellationToken.None));

        Assert.Equal(AccountError.InOtherBoxes, (await Manage(harness, manage => manage.ResetPasswordAsync(manager, boxId, athlete.UserId, CancellationToken.None))).Error);

        await harness.RunAsync<CreateBoxAccount, Outcome<CreatedAccount>>(create => create.ExecuteAsync(manager, boxId, "jefe@plataforma.com", "Jefe", BoxPermissions.None, CancellationToken.None));
        UserAccount platformAdmin = (await harness.WithStoreAsync(store => store.FindUserByEmailAsync(EmailAddress.Create("jefe@plataforma.com"), CancellationToken.None)))!;
        await harness.WithStoreAsync(async store =>
        {
            (await store.FindUserAsync(platformAdmin.Id, CancellationToken.None))!.MakePlatformAdmin();
            await store.SaveChangesAsync(CancellationToken.None);
            return true;
        });

        Assert.Equal(AccountError.InOtherBoxes, (await Manage(harness, manage => manage.ResetPasswordAsync(manager, boxId, platformAdmin.Id, CancellationToken.None))).Error);
    }

    [Fact]
    public async Task AnAthlete_CanLeaveButCannotRemoveOrSuspendOthers()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Caller manager, Caller athlete) = await BoxWithAthleteAsync(harness);

        Assert.Equal(AccountError.Forbidden, (await Manage(harness, manage => manage.RemoveAsync(athlete, boxId, manager.UserId, CancellationToken.None))).Error);
        Assert.Equal(AccountError.Forbidden, (await Manage(harness, manage => manage.ReactivateAsync(athlete, boxId, manager.UserId, CancellationToken.None))).Error);
        Assert.True((await Manage(harness, manage => manage.RemoveAsync(athlete, boxId, athlete.UserId, CancellationToken.None))).Succeeded);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.MembersAsync(athlete, boxId, CancellationToken.None))).Error);
        Assert.True((await harness.SignInAsync("ana@box.com", AccountsHarness.GoodPassword)).Succeeded);
    }

    [Fact]
    public async Task AManager_RemovesAMember_AndSomeoneNotInTheBoxIsNotFound()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Caller manager, Caller athlete) = await BoxWithAthleteAsync(harness);

        Assert.True((await Manage(harness, manage => manage.RemoveAsync(manager, boxId, athlete.UserId, CancellationToken.None))).Succeeded);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.RemoveAsync(manager, boxId, athlete.UserId, CancellationToken.None))).Error);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.ChangePermissionsAsync(manager, boxId, Guid.NewGuid(), BoxPermissions.Coach, CancellationToken.None))).Error);
        Assert.Equal(AccountError.NotFound, (await Manage(harness, manage => manage.ResetPasswordAsync(manager, boxId, athlete.UserId, CancellationToken.None))).Error);
    }

    [Fact]
    public async Task WithATemporaryPassword_NothingInTheBoxCanBeUsedYet()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, _) = await harness.BoxWithAdminAsync();
        Caller manager = await harness.SignedInCallerAsync("admin@box.com");
        CreatedAccount ana = (await harness.RunAsync<CreateBoxAccount, Outcome<CreatedAccount>>(create => create.ExecuteAsync(manager, boxId, "ana@box.com", "Ana", BoxPermissions.None, CancellationToken.None))).Value!;
        Caller anaFirstTime = await harness.SignedInCallerAsync("ana@box.com", ana.TemporaryPassword!);

        Assert.Equal(AccountError.MustChangePassword, (await Manage(harness, manage => manage.MembersAsync(anaFirstTime, boxId, CancellationToken.None))).Error);
    }

    private static async Task<(Guid BoxId, Caller Manager, Caller Athlete)> BoxWithAthleteAsync(AccountsHarness harness)
    {
        (Guid boxId, _) = await harness.BoxWithAdminAsync();
        Caller manager = await harness.SignedInCallerAsync("admin@box.com");
        CreatedAccount ana = (await harness.RunAsync<CreateBoxAccount, Outcome<CreatedAccount>>(create => create.ExecuteAsync(manager, boxId, "ana@box.com", "Ana", BoxPermissions.None, CancellationToken.None))).Value!;
        Caller athlete = await harness.FirstSignInAsync("ana@box.com", ana.TemporaryPassword!);
        return (boxId, manager, athlete);
    }

    private static Task<T> Manage<T>(AccountsHarness harness, Func<ManageBox, Task<T>> action) => harness.RunAsync(action);
}
