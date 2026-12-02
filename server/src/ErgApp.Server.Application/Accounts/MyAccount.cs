using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Application.Accounts;

/// <summary>Who the caller is and the boxes they belong to, each with their permissions there and whether they can use it.</summary>
public sealed class MyAccount(IAccountStore store)
{
    public async Task<Outcome<AccountView>> ExecuteAsync(Caller caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        UserAccount? user = await store.FindUserAsync(caller.UserId, cancellationToken);
        if (user is null)
        {
            return Outcome.Fail<AccountView>(AccountError.NotFound);
        }

        IReadOnlyList<BoxMembership> memberships = await store.MembershipsOfAsync(user.Id, cancellationToken);
        return Outcome.Success(new AccountView(
            user.Id,
            user.Email.Value,
            user.DisplayName,
            user.MustChangePassword,
            user.IsPlatformAdmin,
            [.. memberships.OrderBy(membership => membership.Box.Name, StringComparer.CurrentCulture)
                .Select(membership => new BoxMembershipView(
                    membership.Box.Id,
                    membership.Box.Name,
                    membership.Membership.Permissions,
                    membership.Membership.IsSuspended,
                    membership.Box.IsSuspended,
                    membership.Membership.IsPending))]));
    }
}

public sealed record AccountView(Guid Id, string Email, string DisplayName, bool MustChangePassword, bool IsPlatformAdmin, IReadOnlyList<BoxMembershipView> Boxes);

public sealed record BoxMembershipView(Guid BoxId, string Name, BoxPermissions Permissions, bool IsSuspended, bool BoxIsSuspended, bool IsPending = false);
