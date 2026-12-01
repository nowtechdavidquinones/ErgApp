using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ErgApp.Server.Tests.Accounts;

public sealed class SignInTests
{
    [Fact]
    public async Task RightPassword_OpensASessionWithAShortTokenThatSaysOnlyWhoYouAre()
    {
        await using AccountsHarness harness = new();
        (_, Guid adminId) = await harness.BoxWithAdminAsync();

        Outcome<SignedIn> outcome = await harness.SignInAsync("ADMIN@box.com ", AccountsHarness.GoodPassword);

        Assert.True(outcome.Succeeded);
        JsonWebToken token = new(outcome.Value!.AccessToken);
        Assert.Equal("ES256", token.Alg);
        Assert.Equal(adminId.ToString(), token.Subject);
        Assert.Equal(outcome.Value.SessionId.ToString(), token.GetClaim("sid").Value);
        Assert.Equal(
            ["aud", "exp", "iat", "iss", "nbf", "sid", "stamp", "sub"],
            token.Claims.Select(claim => claim.Type).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(TimeSpan.FromMinutes(10), outcome.Value.AccessTokenExpiresAt - harness.Clock.GetUtcNow());
    }

    [Fact]
    public async Task WrongPasswordAndUnknownEmail_LookTheSame()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();

        Outcome<SignedIn> wrongPassword = await harness.SignInAsync("admin@box.com", "no-es-esta-contraseña");
        Outcome<SignedIn> unknownEmail = await harness.SignInAsync("nadie@box.com", AccountsHarness.GoodPassword);

        Assert.Equal(AccountError.InvalidCredentials, wrongPassword.Error);
        Assert.Equal(AccountError.InvalidCredentials, unknownEmail.Error);
    }

    [Fact]
    public async Task FiveWrongPasswords_LockTheAccountEvenForTheRightOneUntilTheWaitIsOver()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        for (int attempt = 0; attempt < 5; attempt++)
        {
            await harness.SignInAsync("admin@box.com", "mal");
        }

        Outcome<SignedIn> whileLocked = await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword);
        harness.Clock.Advance(TimeSpan.FromMinutes(1));
        Outcome<SignedIn> afterTheWait = await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword);

        Assert.Equal(AccountError.LockedOut, whileLocked.Error);
        Assert.True(afterTheWait.Succeeded);
    }

    [Fact]
    public async Task ABlockedAccount_CannotSignIn()
    {
        await using AccountsHarness harness = new();
        (_, Guid adminId) = await harness.BoxWithAdminAsync();
        await harness.WithStoreAsync(async store =>
        {
            (await store.FindUserAsync(adminId, CancellationToken.None))!.Block();
            await store.SaveChangesAsync(CancellationToken.None);
            return true;
        });

        Outcome<SignedIn> outcome = await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword);

        Assert.Equal(AccountError.Blocked, outcome.Error);
    }

    [Fact]
    public async Task EverySignIn_IsAuditedWithItsAddressAndNeverThePassword()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();

        await harness.SignInAsync("admin@box.com", "contraseña-equivocada");
        await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword);

        List<AuditEntry> audit = await harness.RunAsync<ErgAppDbContext, List<AuditEntry>>(database => database.Set<AuditEntry>().ToListAsync());
        Assert.Contains(audit, entry => entry.Action == "sign_in_failed" && entry.IpAddress == "203.0.113.7");
        Assert.Contains(audit, entry => entry.Action == "signed_in" && entry.Device == "Pixel 8");
        Assert.DoesNotContain(audit, entry => (entry.Detail ?? string.Empty).Contains("contraseña", StringComparison.Ordinal));
    }
}
