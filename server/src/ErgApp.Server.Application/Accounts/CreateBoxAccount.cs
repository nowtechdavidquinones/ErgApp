using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Accounts;

/// <summary>
/// Someone who manages a box adds someone to their own box, and only to it. Someone new gets an account with a temporary password;
/// someone who already has one keeps it and just joins the box.
/// </summary>
public sealed class CreateBoxAccount(IAccountStore store, BoxAccess access, IPasswordHasher hasher, ITemporaryPasswords temporaryPasswords, TimeProvider timeProvider)
{
    public async Task<Outcome<CreatedAccount>> ExecuteAsync(
        Caller caller,
        Guid boxId,
        string? email,
        string? displayName,
        BoxPermissions permissions,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Outcome<BoxCaller> admin = await access.RequireAsync(caller, boxId, BoxPermissions.Manage, cancellationToken);
        if (!admin.Succeeded)
        {
            return Outcome.Fail<CreatedAccount>(admin.Error!.Value);
        }

        if ((permissions & ~BoxPermissions.All) != 0)
        {
            return Outcome.Fail<CreatedAccount>(AccountError.Forbidden);
        }

        if (!EmailAddress.TryCreate(email, out EmailAddress? address))
        {
            return Outcome.Fail<CreatedAccount>(AccountError.InvalidEmail);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        UserAccount? existing = await store.FindUserByEmailAsync(address!, cancellationToken);
        string? temporaryPassword = null;
        UserAccount member;
        if (existing is not null)
        {
            if (await store.FindMembershipAsync(boxId, existing.Id, cancellationToken) is not null)
            {
                return Outcome.Fail<CreatedAccount>(AccountError.AlreadyMember);
            }

            member = existing;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > UserAccount.MaximumDisplayNameLength)
            {
                return Outcome.Fail<CreatedAccount>(AccountError.InvalidName);
            }

            temporaryPassword = temporaryPasswords.Generate();
            member = UserAccount.Create(address!, displayName, hasher.Hash(temporaryPassword), now, mustChangePassword: true);
            store.Add(member);
        }

        store.Add(Membership.Join(boxId, member.Id, permissions, now));
        store.Add(AuditEntry.Record(now, "member_added", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"user {member.Id} with {permissions}"));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(new CreatedAccount(member.Id, member.Email.Value, temporaryPassword));
    }
}
