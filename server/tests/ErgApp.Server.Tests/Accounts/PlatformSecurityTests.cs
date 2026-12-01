using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Platform;
using ErgApp.Server.Application.Setup;
using ErgApp.Server.Infrastructure.Security;

using Microsoft.IdentityModel.JsonWebTokens;

namespace ErgApp.Server.Tests.Accounts;

public sealed class PlatformSecurityTests
{
    [Fact]
    public async Task ThePlatformAdmin_BlocksAnAccount_WhichIsOutEverywhereAndCannotSignIn()
    {
        await using AccountsHarness harness = new(settings: PlatformAdmin());
        Caller platform = await PlatformAdminAsync(harness);
        await harness.BoxWithAdminAsync();
        SignedIn victimSession = (await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Value!;
        PlatformAccountView victim = (await Platform(harness, security => security.FindAsync(platform, "admin@box.com", CancellationToken.None))).Value!;

        Outcome<bool> blocked = await Platform(harness, security => security.BlockAsync(platform, victim.Id, "Cuenta robada, aviso del box", CancellationToken.None));

        Assert.True(blocked.Succeeded);
        string stamp = new JsonWebToken(victimSession.AccessToken).GetClaim("stamp").Value;
        Assert.False(await harness.RunAsync<SessionValidator, bool>(validator => validator.IsValidAsync(victim.Id, victimSession.SessionId, stamp, CancellationToken.None)));
        Assert.Equal(AccountError.Blocked, (await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Error);

        await Platform(harness, security => security.UnblockAsync(platform, victim.Id, "Recuperada por su dueño", CancellationToken.None));

        Assert.True((await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Succeeded);
    }

    [Fact]
    public async Task EveryAction_NeedsAReason()
    {
        await using AccountsHarness harness = new(settings: PlatformAdmin());
        Caller platform = await PlatformAdminAsync(harness);
        (_, Guid adminId) = await harness.BoxWithAdminAsync();

        Assert.Equal(AccountError.ReasonRequired, (await Platform(harness, security => security.BlockAsync(platform, adminId, " ", CancellationToken.None))).Error);
    }

    [Fact]
    public async Task ForAnyoneElse_ThePlatformActionsDoNotExist()
    {
        await using AccountsHarness harness = new();
        (_, Guid adminId) = await harness.BoxWithAdminAsync();
        await harness.BoxWithAdminAsync("Otro", "otro@box.com");
        Caller boxAdmin = await harness.SignedInCallerAsync("otro@box.com");

        Assert.Equal(AccountError.NotFound, (await Platform(harness, security => security.FindAsync(boxAdmin, "admin@box.com", CancellationToken.None))).Error);
        Assert.Equal(AccountError.NotFound, (await Platform(harness, security => security.BlockAsync(boxAdmin, adminId, "Porque sí", CancellationToken.None))).Error);
    }

    [Fact]
    public async Task ThePlatformAdmin_CannotBlockThemselves()
    {
        await using AccountsHarness harness = new(settings: PlatformAdmin());
        Caller platform = await PlatformAdminAsync(harness);

        Assert.Equal(AccountError.Forbidden, (await Platform(harness, security => security.BlockAsync(platform, platform.UserId, "Prueba", CancellationToken.None))).Error);
    }

    [Fact]
    public async Task RevokingSessions_LeavesTheAccountOutButAbleToSignInAgain()
    {
        await using AccountsHarness harness = new(settings: PlatformAdmin());
        Caller platform = await PlatformAdminAsync(harness);
        (_, Guid adminId) = await harness.BoxWithAdminAsync();
        SignedIn session = (await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Value!;

        await Platform(harness, security => security.RevokeSessionsAsync(platform, adminId, "Dispositivo perdido", CancellationToken.None));

        string stamp = new JsonWebToken(session.AccessToken).GetClaim("stamp").Value;
        Assert.False(await harness.RunAsync<SessionValidator, bool>(validator => validator.IsValidAsync(adminId, session.SessionId, stamp, CancellationToken.None)));
        Assert.True((await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Succeeded);
    }

    private static Dictionary<string, string?> PlatformAdmin() => new()
    {
        ["Bootstrap:PlatformAdmin:Email"] = "plataforma@thre3ways.com",
        ["Bootstrap:PlatformAdmin:Name"] = "Plataforma",
    };

    private static async Task<Caller> PlatformAdminAsync(AccountsHarness harness)
    {
        InitialSetupReport report = await harness.RunAsync<InitialSetup, InitialSetupReport>(setup => setup.RunAsync(CancellationToken.None));
        return await harness.FirstSignInAsync("plataforma@thre3ways.com", report.GeneratedPasswords.Single().Password);
    }

    private static Task<T> Platform<T>(AccountsHarness harness, Func<PlatformSecurity, Task<T>> action) => harness.RunAsync(action);
}
