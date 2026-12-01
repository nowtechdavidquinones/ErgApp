using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Tests.Accounts;

public sealed class BoxAccountTests
{
    [Fact]
    public async Task AnAdmin_CreatesAnAccountWithATemporaryPasswordThatMustBeChanged()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, _) = await harness.BoxWithAdminAsync();
        Caller admin = await harness.SignedInCallerAsync("admin@box.com");

        CreatedAccount created = (await Create(harness, admin, boxId, "ana@box.com", BoxRole.Athlete)).Value!;
        Outcome<SignedIn> anaSignsIn = await harness.SignInAsync("ana@box.com", created.TemporaryPassword!);

        Assert.Equal(16, created.TemporaryPassword!.Length);
        Assert.True(anaSignsIn.Succeeded);
        Assert.True(anaSignsIn.Value!.MustChangePassword);
    }

    [Fact]
    public async Task AnAdmin_CannotCreateAccountsInAnotherBox()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        (Guid otherBox, _) = await harness.BoxWithAdminAsync("Otro box", "otro@box.com");
        Caller admin = await harness.SignedInCallerAsync("admin@box.com");

        Outcome<CreatedAccount> outcome = await Create(harness, admin, otherBox, "ana@box.com", BoxRole.Athlete);

        Assert.Equal(AccountError.NotFound, outcome.Error);
        Assert.Null(await harness.WithStoreAsync(store => store.FindUserByEmailAsync(EmailAddress.Create("ana@box.com"), CancellationToken.None)));
    }

    [Theory]
    [InlineData(BoxRole.Athlete)]
    [InlineData(BoxRole.Coach)]
    public async Task OnlyAnAdmin_CreatesAccounts(BoxRole role)
    {
        await using AccountsHarness harness = new();
        (Guid boxId, _) = await harness.BoxWithAdminAsync();
        Caller admin = await harness.SignedInCallerAsync("admin@box.com");
        CreatedAccount member = (await Create(harness, admin, boxId, "coach@box.com", role)).Value!;
        Caller notAdmin = await harness.FirstSignInAsync("coach@box.com", member.TemporaryPassword!);

        Outcome<CreatedAccount> outcome = await Create(harness, notAdmin, boxId, "ana@box.com", BoxRole.Athlete);

        Assert.Equal(AccountError.Forbidden, outcome.Error);
    }

    [Fact]
    public async Task AnAdminWithATemporaryPassword_MustChangeItFirst()
    {
        await using AccountsHarness harness = new();
        Outcome<CreatedBox> box = await harness.RunAsync<CreateBoxWithAdmin, Outcome<CreatedBox>>(create => create.ExecuteAsync("Box", "nuevo@box.com", "Nuevo", CancellationToken.None));
        Caller admin = await harness.SignedInCallerAsync("nuevo@box.com", box.Value!.TemporaryPassword!);

        Outcome<CreatedAccount> outcome = await Create(harness, admin, box.Value.BoxId, "ana@box.com", BoxRole.Athlete);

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
        CreatedAccount ana = (await Create(harness, firstAdmin, firstBox, "ana@box.com", BoxRole.Athlete)).Value!;

        CreatedAccount again = (await Create(harness, secondAdmin, secondBox, "Ana@Box.com", BoxRole.Coach)).Value!;
        Caller anaCaller = await harness.SignedInCallerAsync("ana@box.com", ana.TemporaryPassword!);
        AccountView view = (await harness.RunAsync<MyAccount, Outcome<AccountView>>(account => account.ExecuteAsync(anaCaller, CancellationToken.None))).Value!;

        Assert.Equal(ana.UserId, again.UserId);
        Assert.Null(again.TemporaryPassword);
        Assert.Equal([(firstBox, BoxRole.Athlete), (secondBox, BoxRole.Coach)], view.Boxes.Select(box => (box.BoxId, box.Role)).OrderBy(pair => pair.Item2));
    }

    [Fact]
    public async Task AddingSomeoneAlreadyInTheBox_IsRefused()
    {
        await using AccountsHarness harness = new();
        (Guid boxId, _) = await harness.BoxWithAdminAsync();
        Caller admin = await harness.SignedInCallerAsync("admin@box.com");
        await Create(harness, admin, boxId, "ana@box.com", BoxRole.Athlete);

        Assert.Equal(AccountError.AlreadyMember, (await Create(harness, admin, boxId, "ana@box.com", BoxRole.Coach)).Error);
    }

    [Theory]
    [InlineData("no-es-un-correo", "Ana", AccountError.InvalidEmail)]
    [InlineData("ana@box.com", "  ", AccountError.InvalidName)]
    public async Task BadData_IsRefused(string email, string name, AccountError expected)
    {
        await using AccountsHarness harness = new();
        (Guid boxId, _) = await harness.BoxWithAdminAsync();
        Caller admin = await harness.SignedInCallerAsync("admin@box.com");

        Outcome<CreatedAccount> outcome = await harness.RunAsync<CreateBoxAccount, Outcome<CreatedAccount>>(create => create.ExecuteAsync(admin, boxId, email, name, BoxRole.Athlete, CancellationToken.None));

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

    private static Task<Outcome<CreatedAccount>> Create(AccountsHarness harness, Caller admin, Guid boxId, string email, BoxRole role)
        => harness.RunAsync<CreateBoxAccount, Outcome<CreatedAccount>>(create => create.ExecuteAsync(admin, boxId, email, "Ana", role, CancellationToken.None));
}
