using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Boxes;

/// <summary>
/// A new box with the person who will manage it (and coach in it). Their account is created with a temporary password
/// when they do not have one yet. Who may ask for it is decided before: the platform admin from the app, or whoever
/// runs the server from its console.
/// </summary>
public sealed class CreateBoxWithManager(IAccountStore store, IPasswordHasher hasher, ITemporaryPasswords temporaryPasswords, TimeProvider timeProvider)
{
    public async Task<Outcome<CreatedBox>> ExecuteAsync(
        string? boxName,
        string? managerEmail,
        string? managerName,
        Guid? actorId,
        string origin,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(boxName) || boxName.Trim().Length > Box.MaximumNameLength)
        {
            return Outcome.Fail<CreatedBox>(AccountError.InvalidName);
        }

        Outcome<NewOrExisting> manager = await NewOrExistingAccount.FindOrCreateAsync(store, hasher, temporaryPasswords, managerEmail, managerName, timeProvider.GetUtcNow(), cancellationToken);
        if (!manager.Succeeded)
        {
            return Outcome.Fail<CreatedBox>(manager.Error!.Value);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        UserAccount account = manager.Value!.Account;
        Box box = Box.Create(boxName, now);
        store.Add(box);
        store.Add(Membership.Join(box.Id, account.Id, BoxPermissions.All, now));
        store.Add(AuditEntry.Record(now, "box_created", actorId ?? account.Id, box.Id, detail: $"{origin}; manager {account.Id}"));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(new CreatedBox(box.Id, box.Name, account.Email.Value, manager.Value.TemporaryPassword));
    }
}

public sealed record CreatedBox(Guid BoxId, string Name, string ManagerEmail, string? TemporaryPassword);

/// <summary>The account with that email, or a new one with a temporary password (shown once, changed at first sign-in).</summary>
public sealed record NewOrExisting(UserAccount Account, string? TemporaryPassword);

internal static class NewOrExistingAccount
{
    public static async Task<Outcome<NewOrExisting>> FindOrCreateAsync(
        IAccountStore store,
        IPasswordHasher hasher,
        ITemporaryPasswords temporaryPasswords,
        string? email,
        string? name,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!EmailAddress.TryCreate(email, out EmailAddress? address))
        {
            return Outcome.Fail<NewOrExisting>(AccountError.InvalidEmail);
        }

        UserAccount? existing = await store.FindUserByEmailAsync(address!, cancellationToken);
        if (existing is not null)
        {
            return Outcome.Success(new NewOrExisting(existing, null));
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > UserAccount.MaximumDisplayNameLength)
        {
            return Outcome.Fail<NewOrExisting>(AccountError.InvalidName);
        }

        string temporary = temporaryPasswords.Generate();
        UserAccount account = UserAccount.Create(address!, name, hasher.Hash(temporary), now, mustChangePassword: true);
        store.Add(account);
        return Outcome.Success(new NewOrExisting(account, temporary));
    }
}
