using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Notifications;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Notifications;
using ErgApp.Server.Infrastructure.Persistence;
using ErgApp.Server.Tests.Notifications;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Tests.Accounts;

public sealed class PasswordResetByEmailTests
{
    private const string NewPassword = "otra-contraseña-larga";

    [Fact]
    public async Task ACode_ArrivesByEmail_InTheAppsLanguage_AndOnlyItsHashIsKept()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();

        await Request(harness, "Admin@Box.com", AccountsHarness.Phone with { Language = "ca-ES" });
        await harness.SendNotificationsAsync();

        Delivered email = Assert.Single(harness.Inbox.Messages, message => message.Kind == NotificationKinds.PasswordResetCode);
        string code = TestInbox.CodeIn(email);
        Assert.Equal(("admin@box.com", "ca", "El teu codi per canviar la contrasenya"), (email.Recipient, email.Language, email.Subject));
        Assert.Matches("^[0-9]{8}$", code);
        Assert.DoesNotContain(code, await RawDataAsync(harness));
    }

    [Fact]
    public async Task AnUnknownOrBlockedEmail_GetsTheSameAnswer_AndNothingIsSent()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        await harness.WithStoreAsync(async store =>
        {
            (await store.FindUserByEmailAsync(EmailAddress.Create("admin@box.com"), CancellationToken.None))!.Block();
            await store.SaveChangesAsync(CancellationToken.None);
            return true;
        });

        Outcome<bool> unknown = await Request(harness, "nadie@box.com");
        Outcome<bool> blocked = await Request(harness, "admin@box.com");
        Outcome<bool> nonsense = await Request(harness, "no es un correo");
        await harness.SendNotificationsAsync();

        Assert.All([unknown, blocked, nonsense], outcome => Assert.True(outcome.Succeeded));
        Assert.Empty(harness.Inbox.Messages);
    }

    [Fact]
    public async Task TheRightCode_SetsTheNewPassword_EndsEverySession_AndTellsThePerson()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        Caller signedIn = await harness.SignedInCallerAsync("admin@box.com");
        for (int attempt = 0; attempt < 6; attempt++)
        {
            await harness.SignInAsync("admin@box.com", "contraseña-equivocada");
        }

        string code = await CodeAsync(harness);
        Outcome<bool> reset = await Reset(harness, code[..4] + "-" + code[4..], NewPassword);
        await harness.SendNotificationsAsync();

        Assert.True(reset.Succeeded);
        Assert.True((await harness.SignInAsync("admin@box.com", NewPassword)).Succeeded);
        Assert.NotNull((await harness.WithStoreAsync(store => store.FindSessionAsync(signedIn.SessionId, CancellationToken.None)))!.RevokedAt);
        Assert.Equal(AccountError.InvalidCode, (await Reset(harness, code, "una-tercera-contraseña")).Error);
        Assert.Contains(harness.Inbox.Messages, message => message.Kind == NotificationKinds.PasswordChanged && message.Recipient == "admin@box.com");
    }

    [Fact]
    public async Task FiveWrongCodes_CloseIt_EvenForTheRightOneAfterwards()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        string code = await CodeAsync(harness);
        string wrong = code == "00000000" ? "11111111" : "00000000";

        for (int attempt = 0; attempt < PasswordResetCode.MaximumAttempts; attempt++)
        {
            Assert.Equal(AccountError.InvalidCode, (await Reset(harness, wrong, NewPassword)).Error);
        }

        Assert.Equal(AccountError.InvalidCode, (await Reset(harness, code, NewPassword)).Error);
        Assert.True((await harness.SignInAsync("admin@box.com", AccountsHarness.GoodPassword)).Succeeded);
    }

    [Fact]
    public async Task ACode_Expires_AndANewOneClosesThePreviousOne()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        string first = await CodeAsync(harness);
        string second = await CodeAsync(harness);

        Assert.Equal(AccountError.InvalidCode, (await Reset(harness, first, NewPassword)).Error);
        harness.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.Equal(AccountError.InvalidCode, (await Reset(harness, second, NewPassword)).Error);
    }

    [Fact]
    public async Task AWeakPassword_DoesNotUseUpTheCode()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        string code = await CodeAsync(harness);

        Assert.Equal(AccountError.WeakPassword, (await Reset(harness, code, "corta")).Error);
        Assert.True((await Reset(harness, code, NewPassword)).Succeeded);
    }

    [Fact]
    public async Task OnlyAFewCodesAnHour_SoNobodyCanFloodAnInbox()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();

        for (int request = 0; request < 5; request++)
        {
            Assert.True((await Request(harness, "admin@box.com")).Succeeded);
        }

        await harness.SendNotificationsAsync();
        Assert.Equal(3, harness.Inbox.Messages.Count(message => message.Kind == NotificationKinds.PasswordResetCode));

        harness.Clock.Advance(TimeSpan.FromMinutes(61));
        await Request(harness, "admin@box.com");
        await harness.SendNotificationsAsync();
        Assert.Equal(4, harness.Inbox.Messages.Count(message => message.Kind == NotificationKinds.PasswordResetCode));
    }

    [Fact]
    public async Task SwitchedOff_NeitherPartExists()
    {
        await using AccountsHarness harness = new(settings: new() { ["Accounts:PasswordResetByEmail"] = "false" });
        await harness.BoxWithAdminAsync();

        Assert.Equal(AccountError.NotFound, (await Request(harness, "admin@box.com")).Error);
        Assert.Equal(AccountError.NotFound, (await Reset(harness, "12345678", NewPassword)).Error);
    }

    [Fact]
    public async Task ChangingYourOwnPassword_IsToldByEmail_ButReplacingATemporaryOneIsNot()
    {
        await using AccountsHarness harness = new();
        await harness.BoxWithAdminAsync();
        await harness.SendNotificationsAsync();
        Assert.Empty(harness.Inbox.Messages);

        Caller admin = await harness.SignedInCallerAsync("admin@box.com");
        await harness.RunAsync<ChangePassword, Outcome<SignedIn>>(change => change.ExecuteAsync(admin, AccountsHarness.GoodPassword, NewPassword, CancellationToken.None));
        await harness.SendNotificationsAsync();

        Assert.Equal(NotificationKinds.PasswordChanged, Assert.Single(harness.Inbox.Messages).Kind);
    }

    private static Task<Outcome<bool>> Request(AccountsHarness harness, string email, ClientInfo? client = null)
        => harness.RunAsync<PasswordResetByEmail, Outcome<bool>>(reset => reset.RequestCodeAsync(email, client ?? AccountsHarness.Phone, CancellationToken.None));

    private static Task<Outcome<bool>> Reset(AccountsHarness harness, string code, string password)
        => harness.RunAsync<PasswordResetByEmail, Outcome<bool>>(reset => reset.ResetAsync("admin@box.com", code, password, AccountsHarness.Phone, CancellationToken.None));

    private static async Task<string> CodeAsync(AccountsHarness harness)
    {
        int before = harness.Inbox.Messages.Count;
        await Request(harness, "admin@box.com");
        await harness.SendNotificationsAsync();
        return TestInbox.CodeIn(harness.Inbox.Messages.Skip(before).Single(message => message.Kind == NotificationKinds.PasswordResetCode));
    }

    /// <summary>Everything the outbox still holds, as it is stored.</summary>
    private static Task<string> RawDataAsync(AccountsHarness harness)
        => harness.RunAsync<ErgAppDbContext, string>(async database => string.Join("|", await database.Set<Notification>().Select(notification => notification.Data ?? string.Empty).ToListAsync()));
}
