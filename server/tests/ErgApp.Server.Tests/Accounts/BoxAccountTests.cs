using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Rescue;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Tests.Accounts;

public sealed class BoxAccountTests
{
    [Fact]
    public async Task AManager_CreatesAnAccountWithATemporaryPasswordThatMustBeChanged()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, _) = await harness.BoxWithAdminAsync();
        Caller admin = await harness.SignedInCallerAsync("admin@box.com");

        CreatedAccount created = (await Create(harness, admin, boxId, "ana@box.com", BoxPermissions.None)).Value!;
        Outcome<SignedIn> anaSignsIn = await harness.SignInAsync("ana@box.com", created.TemporaryPassword!);

        Assert.Equal(16, created.TemporaryPassword!.Length);
        Assert.True(anaSignsIn.Succeeded);
        Assert.True(anaSignsIn.Value!.MustChangePassword);
    }

    [Fact]
    public async Task AManager_CannotCreateAccountsInAnotherBox()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        (Guid otherBox, _) = await harness.BoxWithAdminAsync("Otro box", "otro@box.com");
        Caller admin = await harness.SignedInCallerAsync("admin@box.com");

        Outcome<CreatedAccount> outcome = await Create(harness, admin, otherBox, "ana@box.com", BoxPermissions.None);

        Assert.Equal(AccountError.NotFound, outcome.Error);
        Assert.Null(await harness.WithStoreAsync(store => store.FindUserByEmailAsync(EmailAddress.Create("ana@box.com"), CancellationToken.None)));
    }

    [Theory]
    [InlineData(BoxPermissions.None)]
    [InlineData(BoxPermissions.Coach)]
    public async Task OnlyAManager_CreatesAccounts(BoxPermissions permissions)
    {
        await using AccountsHarness harness = new();
        (Guid boxId, _) = await harness.BoxWithAdminAsync();
        Caller admin = await harness.SignedInCallerAsync("admin@box.com");
        CreatedAccount member = (await Create(harness, admin, boxId, "coach@box.com", permissions)).Value!;
        Caller notAdmin = await harness.FirstSignInAsync("coach@box.com", member.TemporaryPassword!);

        Outcome<CreatedAccount> outcome = await Create(harness, notAdmin, boxId, "ana@box.com", BoxPermissions.None);

        Assert.Equal(AccountError.Forbidden, outcome.Error);
    }

    [Fact]
    public async Task AManagerWithATemporaryPassword_MustChangeItFirst()
    {
        await using AccountsHarness harness = new();
        Outcome<CreatedBox> box = await harness.RunAsync<ConsoleRescue, Outcome<CreatedBox>>(rescue => rescue.CreateBoxAsync("Box", "nuevo@box.com", "Nuevo", CancellationToken.None));
        Caller admin = await harness.SignedInCallerAsync("nuevo@box.com", box.Value!.TemporaryPassword!);

        Outcome<CreatedAccount> outcome = await Create(harness, admin, box.Value.BoxId, "ana@box.com", BoxPermissions.None);

        Assert.Equal(AccountError.MustChangePassword, outcome.Error);
    }

    [Fact]
    public async Task SomeoneWithAnAccount_JoinsAnotherBoxKeepingTheirPassword()
    {
        await using AccountsHarness harness = new();
        (Guid firstBox, _) = await harness.BoxWithAdminAsync();
        (Guid secondBox, _) = await harness.BoxWithAdminAsync("Otro box", "otro@box.com");
        Caller firstAdmin = await harness.SignedInCallerAsync("admin@box.com");
        Caller secondAdmin = await harness.SignedInCallerAsync("otro@box.com");
        CreatedAccount ana = (await Create(harness, firstAdmin, firstBox, "ana@box.com", BoxPermissions.None)).Value!;

        CreatedAccount again = (await Create(harness, secondAdmin, secondBox, "Ana@Box.com", BoxPermissions.Coach)).Value!;
        Caller anaCaller = await harness.SignedInCallerAsync("ana@box.com", ana.TemporaryPassword!);
        AccountView view = (await harness.RunAsync<MyAccount, Outcome<AccountView>>(account => account.ExecuteAsync(anaCaller, CancellationToken.None))).Value!;

        Assert.Equal(ana.UserId, again.UserId);
        Assert.Null(again.TemporaryPassword);
        Assert.Equal([(firstBox, BoxPermissions.None), (secondBox, BoxPermissions.Coach)], view.Boxes.Select(box => (box.BoxId, box.Permissions)).OrderBy(pair => pair.Item2));
    }

    [Fact]
    public async Task AddingSomeoneAlreadyInTheBox_IsRefused()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, _) = await harness.BoxWithAdminAsync();
        Caller admin = await harness.SignedInCallerAsync("admin@box.com");
        await Create(harness, admin, boxId, "ana@box.com", BoxPermissions.None);

        Assert.Equal(AccountError.AlreadyMember, (await Create(harness, admin, boxId, "ana@box.com", BoxPermissions.Coach)).Error);
    }

    [Theory]
    [InlineData("no-es-un-correo", "Ana", AccountError.InvalidEmail)]
    [InlineData("ana@box.com", "  ", AccountError.InvalidName)]
    public async Task BadData_IsRefused(string email, string name, AccountError expected)
    {
        await using AccountsHarness harness = new();
        (Guid boxId, _) = await harness.BoxWithAdminAsync();
        Caller admin = await harness.SignedInCallerAsync("admin@box.com");

        Outcome<CreatedAccount> outcome = await harness.RunAsync<CreateBoxAccount, Outcome<CreatedAccount>>(create => create.ExecuteAsync(admin, boxId, email, name, BoxPermissions.None, CancellationToken.None));

        Assert.Equal(expected, outcome.Error);
    }

    [Fact]
    public async Task OpenRegistration_IsSwitchedOffByDefault()
    {
        await using AccountsHarness harness = new();

        Outcome<SignedIn> outcome = await harness.RunAsync<Register, Outcome<SignedIn>>(register => register.ExecuteAsync("ana@box.com", "Ana", AccountsHarness.GoodPassword, AccountsHarness.Phone, CancellationToken.None));

        Assert.Equal(AccountError.RegistrationClosed, outcome.Error);
    }

    [Fact]
    public async Task OpenRegistration_WhenSwitchedOn_CreatesAnAccountWithoutABox()
    {
        await using AccountsHarness harness = new(registrationEnabled: true);

        Outcome<SignedIn> outcome = await harness.RunAsync<Register, Outcome<SignedIn>>(register => register.ExecuteAsync("ana@box.com", "Ana", AccountsHarness.GoodPassword, AccountsHarness.Phone, CancellationToken.None));
        Outcome<SignedIn> twice = await harness.RunAsync<Register, Outcome<SignedIn>>(register => register.ExecuteAsync("ana@box.com", "Ana", AccountsHarness.GoodPassword, AccountsHarness.Phone, CancellationToken.None));

        Assert.True(outcome.Succeeded);
        Assert.False(outcome.Value!.MustChangePassword);
        Assert.Equal(AccountError.EmailTaken, twice.Error);
    }

    private static Task<Outcome<CreatedAccount>> Create(AccountsHarness harness, Caller admin, Guid boxId, string email, BoxPermissions permissions)
        => harness.RunAsync<CreateBoxAccount, Outcome<CreatedAccount>>(create => create.ExecuteAsync(admin, boxId, email, "Ana", permissions, CancellationToken.None));
}
