using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Application.Boxes;

/// <summary>
/// The check every box use case starts with: the caller belongs to this box (otherwise the box does not exist for
/// them), has replaced their temporary password, and has at least the role the action needs.
/// </summary>
public sealed class BoxAccess(IAccountStore store)
{
    public async Task<Outcome<Membership>> RequireAsync(Caller caller, Guid boxId, BoxRole minimum, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Membership? membership = await store.FindMembershipAsync(boxId, caller.UserId, cancellationToken);
        UserAccount? user = membership is null ? null : await store.FindUserAsync(caller.UserId, cancellationToken);
        if (membership is null || user is null)
        {
            return Outcome.Fail<Membership>(AccountError.NotFound);
        }

        if (user.MustChangePassword)
        {
            return Outcome.Fail<Membership>(AccountError.MustChangePassword);
        }

        return membership.CanAtLeast(minimum) ? Outcome.Success(membership) : Outcome.Fail<Membership>(AccountError.Forbidden);
    }
}
