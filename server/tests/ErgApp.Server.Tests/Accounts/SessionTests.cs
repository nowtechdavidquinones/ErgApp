using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Infrastructure.Security;

using Microsoft.IdentityModel.JsonWebTokens;

namespace ErgApp.Server.Tests.Accounts;

public sealed class SessionTests
{
    [Fact]
    public async Task Refresh_HandsOutANewPairAndTheOldRefreshTokenNoLongerWorks()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        SignedIn first = (await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Value!;

        Outcome<SignedIn> renewed = await Refresh(harness, first.RefreshToken);

        Assert.True(renewed.Succeeded);
        Assert.NotEqual(first.RefreshToken, renewed.Value!.RefreshToken);
        Assert.Equal(first.SessionId, renewed.Value.SessionId);
    }

    [Fact]
    public async Task ARefreshTokenUsedTwice_EndsTheWholeSession()
    {
        await using AccountsHarness harness = new();
        (_, Guid adminId) = await harness.BoxWithAdminAsync();
        SignedIn first = (await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Value!;
        SignedIn second = (await Refresh(harness, first.RefreshToken)).Value!;

        Outcome<SignedIn> stolen = await Refresh(harness, first.RefreshToken);
        Outcome<SignedIn> legitimate = await Refresh(harness, second.RefreshToken);

        Assert.Equal(AccountError.InvalidRefreshToken, stolen.Error);
        Assert.Equal(AccountError.InvalidRefreshToken, legitimate.Error);
        Assert.False(await IsValid(harness, adminId, second));
    }

    [Fact]
    public async Task AForgedRefreshToken_IsRejected()
    {
        await using AccountsHarness harness = new();

        Assert.Equal(AccountError.InvalidRefreshToken, (await Refresh(harness, "inventado")).Error);
        Assert.Equal(AccountError.InvalidRefreshToken, (await Refresh(harness, null)).Error);
    }

    [Fact]
    public async Task EachRequest_NeedsALiveSessionAndTheCurrentStamp()
    {
        await using AccountsHarness harness = new();
        (_, Guid adminId) = await harness.BoxWithAdminAsync();
        SignedIn phone = (await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Value!;
        Assert.True(await IsValid(harness, adminId, phone));

        SignedIn tablet = (await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Value!;
        Assert.True(await IsValid(harness, adminId, tablet));

        await harness.RunAsync<MySessions, Outcome<bool>>(sessions => sessions.SignOutAsync(AccountsHarness.CallerOf(phone, adminId), CancellationToken.None));

        Assert.False(await IsValid(harness, adminId, phone));
        Assert.True(await IsValid(harness, adminId, tablet));
    }

    [Fact]
    public async Task SignOutEverywhere_AsksForThePasswordAndThenNoOldTokenWorks()
    {
        await using AccountsHarness harness = new();
        (_, Guid adminId) = await harness.BoxWithAdminAsync();
        SignedIn phone = (await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Value!;
        SignedIn tablet = (await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Value!;
        Caller caller = AccountsHarness.CallerOf(phone, adminId);

        Outcome<bool> wrong = await harness.RunAsync<MySessions, Outcome<bool>>(sessions => sessions.RevokeAllAsync(caller, "no", CancellationToken.None));
        Assert.Equal(AccountError.InvalidCredentials, wrong.Error);
        Assert.True(await IsValid(harness, adminId, tablet));

        Outcome<bool> right = await harness.RunAsync<MySessions, Outcome<bool>>(sessions => sessions.RevokeAllAsync(caller, AccountsHarness.GoodPassword, CancellationToken.None));

        Assert.True(right.Succeeded);
        Assert.False(await IsValid(harness, adminId, phone));
        Assert.False(await IsValid(harness, adminId, tablet));
        Assert.Equal(AccountError.InvalidRefreshToken, (await Refresh(harness, tablet.RefreshToken)).Error);
    }

    [Fact]
    public async Task ListAndRevoke_OnlyTouchTheCallersOwnSessions()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, Guid adminId) = await harness.BoxWithAdminAsync();
        Caller admin = await harness.SignedInCallerAsync("admin@box.com");
        await harness.BoxWithAdminAsync("Otro box", "otro@box.com");
        Caller other = await harness.SignedInCallerAsync("otro@box.com");
        _ = boxId;

        IReadOnlyList<SessionView> mine = await harness.RunAsync<MySessions, IReadOnlyList<SessionView>>(sessions => sessions.ListAsync(admin, CancellationToken.None));
        Outcome<bool> revokeOthers = await harness.RunAsync<MySessions, Outcome<bool>>(sessions => sessions.RevokeAsync(admin, other.SessionId, CancellationToken.None));

        Assert.Contains(mine, session => session.Id == admin.SessionId && session.IsCurrent);
        Assert.DoesNotContain(mine, session => session.Id == other.SessionId);
        Assert.Equal(AccountError.NotFound, revokeOthers.Error);
        Assert.True(await harness.RunAsync<SessionValidator, bool>(validator => validator.IsValidAsync(other.UserId, other.SessionId, Stamp(harness, other.UserId), CancellationToken.None)));
        Assert.NotEqual(adminId, other.UserId);
    }

    private static Task<Outcome<SignedIn>> Refresh(AccountsHarness harness, string? refreshToken)
        => harness.RunAsync<RefreshSession, Outcome<SignedIn>>(refresh => refresh.ExecuteAsync(refreshToken, AccountsHarness.Phone, CancellationToken.None));

    private static Task<bool> IsValid(AccountsHarness harness, Guid userId, SignedIn signedIn)
    {
        string stamp = new JsonWebToken(signedIn.AccessToken).GetClaim("stamp").Value;
        return harness.RunAsync<SessionValidator, bool>(validator => validator.IsValidAsync(userId, signedIn.SessionId, stamp, CancellationToken.None));
    }

    private static string Stamp(AccountsHarness harness, Guid userId)
        => harness.WithStoreAsync(store => store.FindUserAsync(userId, CancellationToken.None)).GetAwaiter().GetResult()!.SecurityStamp;
}
