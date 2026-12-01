using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Rescue;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Tests.Accounts;

/// <summary>The total rescue from the server's console, for when nobody can sign in to put things right.</summary>
public sealed class ConsoleRescueTests
{
    [Fact]
    public async Task ResetPassword_WorksForAnyAccount_PlatformAdminsIncluded_AndEndsItsSessions()
    {
        await using AccountsHarness harness = new();
        NewOrExisting platform = (await Rescue(harness, rescue => rescue.MakePlatformAdminAsync("plataforma@thre3ways.com", "Plataforma", CancellationToken.None))).Value!;
        Caller signedIn = await harness.FirstSignInAsync("plataforma@thre3ways.com", platform.TemporaryPassword!);

        Outcome<string> reset = await Rescue(harness, rescue => rescue.ResetPasswordAsync("Plataforma@Thre3ways.com", CancellationToken.None));

        Assert.True(reset.Succeeded);
        Assert.NotNull((await harness.WithStoreAsync(store => store.FindSessionAsync(signedIn.SessionId, CancellationToken.None)))!.RevokedAt);
        Assert.True((await harness.SignInAsync("plataforma@thre3ways.com", reset.Value!)).Value!.MustChangePassword);
        Assert.Equal(AccountError.NotFound, (await Rescue(harness, rescue => rescue.ResetPasswordAsync("nadie@thre3ways.com", CancellationToken.None))).Error);
    }

    [Fact]
    public async Task Unblock_LiftsABlockAndALockout()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        for (int attempt = 0; attempt < 6; attempt++)
        {
            await harness.SignInAsync("admin@box.com", "contraseña-equivocada");
        }

        await harness.WithStoreAsync(async store =>
        {
            (await store.FindUserByEmailAsync(EmailAddress.Create("admin@box.com"), CancellationToken.None))!.Block();
            await store.SaveChangesAsync(CancellationToken.None);
            return true;
        });

        Assert.True((await Rescue(harness, rescue => rescue.UnblockAsync("admin@box.com", CancellationToken.None))).Succeeded);
        Assert.True((await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Succeeded);
    }

    [Fact]
    public async Task MakePlatformAdmin_KeepsTheExistingPassword_OrCreatesTheAccount()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();

        NewOrExisting existing = (await Rescue(harness, rescue => rescue.MakePlatformAdminAsync("admin@box.com", null, CancellationToken.None))).Value!;
        Outcome<NewOrExisting> nameless = await Rescue(harness, rescue => rescue.MakePlatformAdminAsync("nuevo@thre3ways.com", null, CancellationToken.None));

        Assert.Null(existing.TemporaryPassword);
        Assert.True(existing.Account.IsPlatformAdmin);
        Assert.Equal(AccountError.InvalidName, nameless.Error);
    }

    [Fact]
    public async Task CreateBox_AndReactivateBox_FromTheConsole()
    {
        await using AccountsHarness harness = new();
        CreatedBox box = (await Rescue(harness, rescue => rescue.CreateBoxAsync("Box de rescate", "jefa@box.com", "Jefa", CancellationToken.None))).Value!;
        Caller manager = await harness.FirstSignInAsync("jefa@box.com", box.TemporaryPassword!);
        await harness.WithStoreAsync(async store =>
        {
            (await store.FindBoxAsync(box.BoxId, CancellationToken.None))!.Suspend(DateTimeOffset.UtcNow);
            await store.SaveChangesAsync(CancellationToken.None);
            return true;
        });

        Assert.Equal(AccountError.BoxSuspended, (await harness.RunAsync<ManageBox, Outcome<BoxView>>(manage => manage.DetailsAsync(manager, box.BoxId, CancellationToken.None))).Error);
        Assert.Equal("Box de rescate", (await Rescue(harness, rescue => rescue.ReactivateBoxAsync(box.BoxId, CancellationToken.None))).Value);
        BoxView view = (await harness.RunAsync<ManageBox, Outcome<BoxView>>(manage => manage.DetailsAsync(manager, box.BoxId, CancellationToken.None))).Value!;
        Assert.Equal(BoxPermissions.All, view.MyPermissions);
    }

    private static Task<T> Rescue<T>(AccountsHarness harness, Func<ConsoleRescue, Task<T>> action) => harness.RunAsync(action);
}
