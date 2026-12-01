using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Rescue;

/// <summary>
/// The last way back in, for whoever runs the server, from its console only (there is no endpoint for any of this):
/// when nobody can sign in to manage the platform. Each action is audited as done from the console.
/// </summary>
public sealed class ConsoleRescue(
    IAccountStore store,
    CreateBoxWithManager createBox,
    IPasswordHasher hasher,
    ITemporaryPasswords temporaryPasswords,
    ISessionCache cache,
    TimeProvider timeProvider)
{
    private const string FromConsole = "from the server console";

    public Task<Outcome<CreatedBox>> CreateBoxAsync(string? name, string? managerEmail, string? managerName, CancellationToken cancellationToken)
        => createBox.ExecuteAsync(name, managerEmail, managerName, null, FromConsole, cancellationToken);

    /// <summary>A temporary password for any account, platform admins included; every session of it ends.</summary>
    public async Task<Outcome<string>> ResetPasswordAsync(string? email, CancellationToken cancellationToken)
    {
        UserAccount? user = await FindAsync(email, cancellationToken);
        if (user is null)
        {
            return Outcome.Fail<string>(AccountError.NotFound);
        }

        string temporary = temporaryPasswords.Generate();
        DateTimeOffset now = timeProvider.GetUtcNow();
        user.ResetPassword(hasher.Hash(temporary));
        await MySessions.RevokeEveryAsync(store, user.Id, now, cancellationToken);
        store.Add(AuditEntry.Record(now, "password_reset_from_console", user.Id, detail: FromConsole));
        await store.SaveChangesAsync(cancellationToken);
        cache.Forget(user.Id);
        return Outcome.Success(temporary);
    }

    /// <summary>Lifts a block and any lockout from failed sign-ins.</summary>
    public async Task<Outcome<bool>> UnblockAsync(string? email, CancellationToken cancellationToken)
    {
        UserAccount? user = await FindAsync(email, cancellationToken);
        if (user is null)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        user.Unblock();
        user.RecordSignIn();
        store.Add(AuditEntry.Record(timeProvider.GetUtcNow(), "account_unblocked_from_console", user.Id, detail: FromConsole));
        await store.SaveChangesAsync(cancellationToken);
        cache.Forget(user.Id);
        return Outcome.Success(true);
    }

    /// <summary>Makes the account a platform admin, creating it with a temporary password when it does not exist.</summary>
    public async Task<Outcome<NewOrExisting>> MakePlatformAdminAsync(string? email, string? name, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        Outcome<NewOrExisting> person = await NewOrExistingAccount.FindOrCreateAsync(store, hasher, temporaryPasswords, email, name, now, cancellationToken);
        if (!person.Succeeded)
        {
            return person;
        }

        UserAccount account = person.Value!.Account;
        account.MakePlatformAdmin();
        store.Add(AuditEntry.Record(now, "platform_admin_granted", account.Id, detail: FromConsole));
        await store.SaveChangesAsync(cancellationToken);
        return person;
    }

    public async Task<Outcome<string>> ReactivateBoxAsync(Guid boxId, CancellationToken cancellationToken)
    {
        Box? box = await store.FindBoxAsync(boxId, cancellationToken);
        if (box is null)
        {
            return Outcome.Fail<string>(AccountError.NotFound);
        }

        box.Reactivate();
        store.Add(AuditEntry.Record(timeProvider.GetUtcNow(), "box_reactivated", null, box.Id, detail: FromConsole));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(box.Name);
    }

    private async Task<UserAccount?> FindAsync(string? email, CancellationToken cancellationToken)
        => EmailAddress.TryCreate(email, out EmailAddress? address) ? await store.FindUserByEmailAsync(address!, cancellationToken) : null;
}
