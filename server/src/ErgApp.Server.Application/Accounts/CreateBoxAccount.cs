using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Accounts;

/// <summary>
/// A box admin adds someone to their own box, and only to it. Someone new gets an account with a temporary password;
/// someone who already has one keeps it and just joins the box.
/// </summary>
public sealed class CreateBoxAccount(IAccountStore store, IPasswordHasher hasher, ITemporaryPasswords temporaryPasswords, TimeProvider timeProvider)
{
    public async Task<Outcome<CreatedAccount>> ExecuteAsync(
        Caller caller,
        Guid boxId,
        string? email,
        string? displayName,
        BoxRole role,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        UserAccount? admin = await store.FindUserAsync(caller.UserId, cancellationToken);
        Membership? adminMembership = await store.FindMembershipAsync(boxId, caller.UserId, cancellationToken);
        if (admin is null || adminMembership is null)
        {
            return Outcome.Fail<CreatedAccount>(AccountError.NotFound);
        }

        if (!adminMembership.CanAtLeast(BoxRole.Admin))
        {
            return Outcome.Fail<CreatedAccount>(AccountError.Forbidden);
        }

        if (admin.MustChangePassword)
        {
            return Outcome.Fail<CreatedAccount>(AccountError.MustChangePassword);
        }

        if (!Enum.IsDefined(role))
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

        store.Add(Membership.Join(boxId, member.Id, role, now));
        store.Add(AuditEntry.Record(now, "member_added", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"user {member.Id} as {role}"));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(new CreatedAccount(member.Id, member.Email.Value, temporaryPassword));
    }
}
