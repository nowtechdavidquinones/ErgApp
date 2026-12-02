using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Boxes;

/// <summary>
/// A box's own management. Every member sees the box and its members; those with the manage permission rename it,
/// give permissions, suspend, reactivate and remove people, and reset the password of someone who is only in this box.
/// Anyone may leave. A box never ends up without someone active who can manage it.
/// </summary>
public sealed class ManageBox(
    IAccountStore store,
    BoxAccess access,
    IPasswordHasher hasher,
    ITemporaryPasswords temporaryPasswords,
    ISessionCache cache,
    TimeProvider timeProvider)
{
    public async Task<Outcome<BoxView>> DetailsAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> mine = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<BoxView>(mine.Error!.Value);
        }

        Box box = mine.Value!.Box;
        IReadOnlyList<BoxMember> members = await store.MembersOfAsync(boxId, cancellationToken);
        return Outcome.Success(new BoxView(box.Id, box.Name, mine.Value.Membership.Permissions, members.Count(member => !member.Membership.IsPending), box.CreatedAt, box.TimeZone, box.HidesRankingsByDefault, box.AgeBands.Limits));
    }

    public async Task<Outcome<IReadOnlyList<MemberView>>> MembersAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> mine = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<IReadOnlyList<MemberView>>(mine.Error!.Value);
        }

        // Those waiting to be accepted are only the managers' business: the rest of the box does not see them.
        bool manages = mine.Value!.Membership.Has(BoxPermissions.Manage);
        IReadOnlyList<BoxMember> members = await store.MembersOfAsync(boxId, cancellationToken);
        return Outcome.Success<IReadOnlyList<MemberView>>([.. members
            .Where(member => manages || !member.Membership.IsPending)
            .OrderByDescending(member => member.Membership.IsPending)
            .ThenByDescending(member => member.Membership.Permissions)
            .ThenBy(member => member.User.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(member => new MemberView(
                member.User.Id,
                member.User.DisplayName,
                manages ? member.User.Email.Value : null,
                member.Membership.Permissions,
                member.Membership.IsSuspended,
                member.Membership.JoinedAt,
                member.Membership.IsPending))]);
    }

    public async Task<Outcome<bool>> RenameAsync(Caller caller, Guid boxId, string? name, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> mine = await access.RequireAsync(caller, boxId, BoxPermissions.Manage, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<bool>(mine.Error!.Value);
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > Box.MaximumNameLength)
        {
            return Outcome.Fail<bool>(AccountError.InvalidName);
        }

        mine.Value!.Box.Rename(name);
        Audit(caller, boxId, "box_renamed", null);
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>The box's clock, which decides what «today» is for its WOD and its challenges.</summary>
    public async Task<Outcome<bool>> ChangeTimeZoneAsync(Caller caller, Guid boxId, string? timeZone, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> mine = await access.RequireAsync(caller, boxId, BoxPermissions.Manage, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<bool>(mine.Error!.Value);
        }

        if (!Box.IsKnownTimeZone(timeZone))
        {
            return Outcome.Fail<bool>(AccountError.InvalidTimeZone);
        }

        mine.Value!.Box.ChangeTimeZone(timeZone!);
        Audit(caller, boxId, "time_zone_changed", timeZone);
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>Whether new WODs and challenges start with their ranking hidden from athletes until they close.</summary>
    public async Task<Outcome<bool>> ChangeRankingDefaultAsync(Caller caller, Guid boxId, bool hidden, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> mine = await access.RequireAsync(caller, boxId, BoxPermissions.Manage, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<bool>(mine.Error!.Value);
        }

        mine.Value!.Box.HideRankingsByDefault(hidden);
        Audit(caller, boxId, "ranking_default_changed", hidden ? "hidden" : "shown");
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>The ages where the box's rankings start a new age group; Concept2's unless the box chooses others.</summary>
    public async Task<Outcome<bool>> ChangeAgeBandsAsync(Caller caller, Guid boxId, IReadOnlyList<int>? limits, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> mine = await access.RequireAsync(caller, boxId, BoxPermissions.Manage, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<bool>(mine.Error!.Value);
        }

        if (!AgeBands.AreValid(limits))
        {
            return Outcome.Fail<bool>(AccountError.InvalidAgeGroups);
        }

        AgeBands bands = AgeBands.Of(limits!);
        mine.Value!.Box.UseAgeBands(bands);
        Audit(caller, boxId, "age_groups_changed", bands.Stored);
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    public async Task<Outcome<bool>> ChangePermissionsAsync(Caller caller, Guid boxId, Guid userId, BoxPermissions permissions, CancellationToken cancellationToken)
    {
        Outcome<Membership> target = await TargetAsync(caller, boxId, userId, cancellationToken);
        if (!target.Succeeded)
        {
            return Outcome.Fail<bool>(target.Error!.Value);
        }

        if ((permissions & ~BoxPermissions.All) != 0)
        {
            return Outcome.Fail<bool>(AccountError.Forbidden);
        }

        Membership member = target.Value!;
        bool losesManage = member.IsActiveManager && !permissions.HasFlag(BoxPermissions.Manage);
        if (losesManage && await ActiveManagersAsync(boxId, cancellationToken) <= 1)
        {
            return Outcome.Fail<bool>(AccountError.LastManager);
        }

        BoxPermissions before = member.Permissions;
        member.ChangePermissions(permissions);
        Audit(caller, boxId, "permissions_changed", $"user {userId}: {before} -> {permissions}");
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>The member stays in the box with their results, but cannot use it; their other boxes are untouched.</summary>
    public async Task<Outcome<bool>> SuspendAsync(Caller caller, Guid boxId, Guid userId, CancellationToken cancellationToken)
    {
        if (userId == caller?.UserId)
        {
            return Outcome.Fail<bool>(AccountError.Forbidden);
        }

        Outcome<Membership> target = await TargetAsync(caller!, boxId, userId, cancellationToken);
        if (!target.Succeeded)
        {
            return Outcome.Fail<bool>(target.Error!.Value);
        }

        if (target.Value!.IsActiveManager && await ActiveManagersAsync(boxId, cancellationToken) <= 1)
        {
            return Outcome.Fail<bool>(AccountError.LastManager);
        }

        target.Value.Suspend(timeProvider.GetUtcNow());
        Audit(caller!, boxId, "member_suspended", $"user {userId}");
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    public async Task<Outcome<bool>> ReactivateAsync(Caller caller, Guid boxId, Guid userId, CancellationToken cancellationToken)
    {
        Outcome<Membership> target = await TargetAsync(caller, boxId, userId, cancellationToken);
        if (!target.Succeeded)
        {
            return Outcome.Fail<bool>(target.Error!.Value);
        }

        target.Value!.Reactivate();
        Audit(caller, boxId, "member_reactivated", $"user {userId}");
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>
    /// A temporary password for someone who lost theirs. Only for someone who is in no other box and is not a platform
    /// admin: otherwise a box's manager could take over an account that matters elsewhere.
    /// </summary>
    public async Task<Outcome<string>> ResetPasswordAsync(Caller caller, Guid boxId, Guid userId, CancellationToken cancellationToken)
    {
        if (userId == caller?.UserId)
        {
            return Outcome.Fail<string>(AccountError.Forbidden);
        }

        Outcome<Membership> target = await TargetAsync(caller!, boxId, userId, cancellationToken);
        if (!target.Succeeded)
        {
            return Outcome.Fail<string>(target.Error!.Value);
        }

        UserAccount user = (await store.FindUserAsync(userId, cancellationToken))!;
        if (user.IsPlatformAdmin || (await store.MembershipsOfAsync(userId, cancellationToken)).Count > 1)
        {
            return Outcome.Fail<string>(AccountError.InOtherBoxes);
        }

        string temporary = temporaryPasswords.Generate();
        DateTimeOffset now = timeProvider.GetUtcNow();
        user.ResetPassword(hasher.Hash(temporary));
        await MySessions.RevokeEveryAsync(store, userId, now, cancellationToken);
        Audit(caller!, boxId, "password_reset_by_manager", $"user {userId}");
        await store.SaveChangesAsync(cancellationToken);
        cache.Forget(userId);
        return Outcome.Success(temporary);
    }

    /// <summary>A manager removes someone, or anyone leaves the box by removing themselves, even while suspended. Their account stays.</summary>
    public async Task<Outcome<bool>> RemoveAsync(Caller caller, Guid boxId, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Membership? target;
        string action;
        if (userId == caller.UserId)
        {
            target = await store.FindMembershipAsync(boxId, userId, cancellationToken);
            UserAccount? user = target is null ? null : await store.FindUserAsync(userId, cancellationToken);
            if (target is null || user is null)
            {
                return Outcome.Fail<bool>(AccountError.NotFound);
            }

            if (user.MustChangePassword)
            {
                return Outcome.Fail<bool>(AccountError.MustChangePassword);
            }

            action = "left_box";
        }
        else
        {
            Outcome<Membership> found = await TargetAsync(caller, boxId, userId, cancellationToken);
            if (!found.Succeeded)
            {
                return Outcome.Fail<bool>(found.Error!.Value);
            }

            target = found.Value!;
            action = "member_removed";
        }

        if (target.IsActiveManager && await ActiveManagersAsync(boxId, cancellationToken) <= 1)
        {
            return Outcome.Fail<bool>(AccountError.LastManager);
        }

        store.Remove(target);
        Audit(caller, boxId, action, $"user {userId}");
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>The caller manages this box, and the person acted on is in it.</summary>
    private async Task<Outcome<Membership>> TargetAsync(Caller caller, Guid boxId, Guid userId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> mine = await access.RequireAsync(caller, boxId, BoxPermissions.Manage, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<Membership>(mine.Error!.Value);
        }

        Membership? target = userId == caller.UserId ? mine.Value!.Membership : await store.FindMembershipAsync(boxId, userId, cancellationToken);
        return target is null ? Outcome.Fail<Membership>(AccountError.NotFound) : Outcome.Success(target);
    }

    private async Task<int> ActiveManagersAsync(Guid boxId, CancellationToken cancellationToken)
        => (await store.MembersOfAsync(boxId, cancellationToken)).Count(member => member.Membership.IsActiveManager);

    private void Audit(Caller caller, Guid boxId, string action, string? detail)
        => store.Add(AuditEntry.Record(timeProvider.GetUtcNow(), action, caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, detail));
}
