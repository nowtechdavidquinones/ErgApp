using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Setup;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Tests.Accounts;

public sealed class InitialSetupTests
{
    private static readonly Dictionary<string, string?> s_bootstrap = new()
    {
        ["Bootstrap:PlatformAdmin:Email"] = "plataforma@thre3ways.com",
        ["Bootstrap:PlatformAdmin:Name"] = "Plataforma",
        ["Bootstrap:Box:Name"] = "Box de prueba",
        ["Bootstrap:Box:Admin:Email"] = "admin@box.com",
        ["Bootstrap:Box:Admin:Name"] = "Admin",
    };

    [Fact]
    public async Task TheFirstStart_CreatesThePlatformAdminAndTheFirstBoxWithTemporaryPasswords()
    {
        await using AccountsHarness harness = new(settings: s_bootstrap);

        InitialSetupReport report = await Setup(harness);

        Assert.Equal(["admin@box.com", "plataforma@thre3ways.com"], report.GeneratedPasswords.Select(password => password.Email).Order(StringComparer.Ordinal));
        string boxAdminPassword = report.GeneratedPasswords.Single(password => password.Email == "admin@box.com").Password;
        Caller admin = await harness.SignedInCallerAsync("admin@box.com", boxAdminPassword);
        AccountView view = (await harness.RunAsync<MyAccount, Outcome<AccountView>>(account => account.ExecuteAsync(admin, CancellationToken.None))).Value!;
        Assert.True(view.MustChangePassword);
        Assert.Equal(("Box de prueba", BoxPermissions.All), (view.Boxes.Single().Name, view.Boxes.Single().Permissions));
        UserAccount platform = (await harness.WithStoreAsync(store => store.FindUserByEmailAsync(EmailAddress.Create("plataforma@thre3ways.com"), CancellationToken.None)))!;
        Assert.True(platform.IsPlatformAdmin);
    }

    [Fact]
    public async Task EveryLaterStart_ChangesNothing()
    {
        await using AccountsHarness harness = new(settings: s_bootstrap);
        await Setup(harness);

        InitialSetupReport again = await Setup(harness);

        Assert.Empty(again.GeneratedPasswords);
        Assert.Single(await harness.WithStoreAsync(store => store.MembershipsOfAsync(
            store.FindUserByEmailAsync(EmailAddress.Create("admin@box.com"), CancellationToken.None).Result!.Id, CancellationToken.None)));
    }

    [Fact]
    public async Task ADatabaseThatAlreadyHasBoxes_DoesNotGetTheConfiguredOne()
    {
        await using AccountsHarness harness = new(settings: s_bootstrap);
        await harness.BoxWithAdminAsync("Box real", "real@box.com");

        InitialSetupReport report = await Setup(harness);

        Assert.DoesNotContain(report.GeneratedPasswords, password => password.Email == "admin@box.com");
        Assert.Contains(report.Done, line => line.Contains("already has boxes", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AGivenPassword_IsUsedAndMustStillBeChanged()
    {
        await using AccountsHarness harness = new(settings: new(s_bootstrap) { ["Bootstrap:Box:Admin:Password"] = "contraseña-de-arranque" });

        InitialSetupReport report = await Setup(harness);

        Assert.DoesNotContain(report.GeneratedPasswords, password => password.Email == "admin@box.com");
        Outcome<SignedIn> signedIn = await harness.SignInAsync("admin@box.com", "contraseña-de-arranque");
        Assert.True(signedIn.Value!.MustChangePassword);
    }

    [Fact]
    public async Task AWeakGivenPassword_StopsTheStart()
    {
        await using AccountsHarness harness = new(settings: new(s_bootstrap) { ["Bootstrap:PlatformAdmin:Password"] = "corta" });

        InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(() => Setup(harness));

        Assert.Contains("too_short", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnExistingAccountNamedAsPlatformAdmin_BecomesItKeepingItsPassword()
    {
        await using AccountsHarness harness = new(settings: new() { ["Bootstrap:PlatformAdmin:Email"] = "admin@box.com" });
        await harness.BoxWithAdminAsync();

        InitialSetupReport report = await Setup(harness);

        Assert.Empty(report.GeneratedPasswords);
        Assert.True((await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Succeeded);
        Assert.True((await harness.WithStoreAsync(store => store.FindUserByEmailAsync(EmailAddress.Create("admin@box.com"), CancellationToken.None)))!.IsPlatformAdmin);
    }

    [Fact]
    public async Task NothingConfigured_CreatesNothing()
    {
        await using AccountsHarness harness = new();

        InitialSetupReport report = await Setup(harness);

        Assert.Empty(report.Done);
        Assert.False(await harness.WithStoreAsync(store => store.AnyBoxAsync(CancellationToken.None)));
    }

    private static Task<InitialSetupReport> Setup(AccountsHarness harness)
        => harness.RunAsync<InitialSetup, InitialSetupReport>(setup => setup.RunAsync(CancellationToken.None));
}
