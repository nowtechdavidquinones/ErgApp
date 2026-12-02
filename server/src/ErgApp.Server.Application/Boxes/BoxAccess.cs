using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Application.Boxes;

/// <summary>
/// The check every box use case starts with, whatever the app shows or hides: the caller belongs to this box
/// (otherwise the box does not exist for them), has replaced their temporary password, the box is not suspended, they
/// are not suspended in it, and they have the permissions the action needs.
/// </summary>
public sealed class BoxAccess(IAccountStore store)
{
    public async Task<Outcome<BoxCaller>> RequireAsync(Caller caller, Guid boxId, BoxPermissions needed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Membership? membership = await store.FindMembershipAsync(boxId, caller.UserId, cancellationToken);
        UserAccount? user = membership is null ? null : await store.FindUserAsync(caller.UserId, cancellationToken);
        Box? box = membership is null ? null : await store.FindBoxAsync(boxId, cancellationToken);
        if (membership is null || user is null || box is null)
        {
            return Outcome.Fail<BoxCaller>(AccountError.NotFound);
        }

        if (user.MustChangePassword)
        {
            return Outcome.Fail<BoxCaller>(AccountError.MustChangePassword);
        }

        if (box.IsSuspended)
        {
            return Outcome.Fail<BoxCaller>(AccountError.BoxSuspended);
        }

        if (membership.IsSuspended)
        {
            return Outcome.Fail<BoxCaller>(AccountError.SuspendedInBox);
        }

        if (membership.IsPending)
        {
            return Outcome.Fail<BoxCaller>(AccountError.PendingInBox);
        }

        return membership.Has(needed) ? Outcome.Success(new BoxCaller(box, membership)) : Outcome.Fail<BoxCaller>(AccountError.Forbidden);
    }
}

/// <summary>The box and the caller's membership in it, once the access check has passed.</summary>
public sealed record BoxCaller(Box Box, Membership Membership);
