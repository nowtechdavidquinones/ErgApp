using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Infrastructure.Security;

using Microsoft.IdentityModel.JsonWebTokens;

namespace ErgApp.Server.Tests.Accounts;

public sealed class PasswordTests
{
    [Theory]
    [InlineData("corta", PasswordPolicy.TooShort)]
    [InlineData("contraseña-filtrada", PasswordPolicy.Breached)]
    public async Task ChangePassword_ToAWeakOne_IsRefusedWithTheReason(string newPassword, string reason)
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        Caller caller = await harness.SignedInCallerAsync("admin@box.com");

        Outcome<SignedIn> outcome = await harness.RunAsync<ChangePassword, Outcome<SignedIn>>(change => change.ExecuteAsync(caller, AccountsHarness.GoodPassword, newPassword, CancellationToken.None));

        Assert.Equal(AccountError.WeakPassword, outcome.Error);
        Assert.Equal([reason], outcome.Details);
    }

    [Fact]
    public async Task ChangePassword_WithTheWrongCurrentOne_IsRefused()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        Caller caller = await harness.SignedInCallerAsync("admin@box.com");

        Outcome<SignedIn> outcome = await harness.RunAsync<ChangePassword, Outcome<SignedIn>>(change => change.ExecuteAsync(caller, "no-es-la-mia", "otra-contraseña-larga", CancellationToken.None));

        Assert.Equal(AccountError.InvalidCredentials, outcome.Error);
    }

    [Fact]
    public async Task ChangePassword_EndsEveryOtherSessionAndKeepsThisDeviceSignedIn()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        Caller phone = await harness.SignedInCallerAsync("admin@box.com");
        Caller tablet = await harness.SignedInCallerAsync("admin@box.com");

        SignedIn renewed = (await harness.RunAsync<ChangePassword, Outcome<SignedIn>>(change => change.ExecuteAsync(phone, AccountsHarness.GoodPassword, "otra-contraseña-larga", CancellationToken.None))).Value!;

        string newStamp = new JsonWebToken(renewed.AccessToken).GetClaim("stamp").Value;
        Assert.True(await harness.RunAsync<SessionValidator, bool>(validator => validator.IsValidAsync(phone.UserId, renewed.SessionId, newStamp, CancellationToken.None)));
        Assert.False(await harness.RunAsync<SessionValidator, bool>(validator => validator.IsValidAsync(tablet.UserId, tablet.SessionId, newStamp, CancellationToken.None)));
        Assert.Equal(AccountError.InvalidCredentials, (await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Error);
        Assert.True((await harness.SignInAsync("admin@box.com", "otra-contraseña-larga")).Succeeded);
    }
}

public sealed class PasswordLengthTests
{
    [Fact]
    public async Task TheMinimumLength_IsWhatTheInstallationConfigures()
    {
        await using AccountsHarness harness = new(settings: new() { ["Accounts:PasswordMinimumLength"] = "14" });
        await harness.BoxWithAdminAsync();
        Caller caller = await harness.SignedInCallerAsync("admin@box.com");

        Outcome<SignedIn> thirteen = await harness.RunAsync<ChangePassword, Outcome<SignedIn>>(change => change.ExecuteAsync(caller, AccountsHarness.GoodPassword, "trece-letras!", CancellationToken.None));

        Assert.Equal([PasswordPolicy.TooShort], thirteen.Details);
    }

    [Fact]
    public async Task AMinimumBelowEight_IsRefusedSoTheServerDoesNotStart()
    {
        await using AccountsHarness harness = new(settings: new() { ["Accounts:PasswordMinimumLength"] = "6" });

        Microsoft.Extensions.Options.OptionsValidationException failure = await Assert.ThrowsAsync<Microsoft.Extensions.Options.OptionsValidationException>(
            () => harness.RunAsync<Microsoft.Extensions.Options.IOptions<AccountOptions>, AccountOptions>(options => Task.FromResult(options.Value)));

        Assert.Contains("PasswordMinimumLength", failure.Message, StringComparison.Ordinal);
    }
}
