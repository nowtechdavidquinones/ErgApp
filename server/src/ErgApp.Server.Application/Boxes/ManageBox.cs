using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Boxes;

/// <summary>
/// A box's own management: everyone in it sees the box and its members; only its admins rename it, change roles and
/// remove people. Anyone may leave. A box never ends up without an admin.
/// </summary>
public sealed class ManageBox(IAccountStore store, BoxAccess access, TimeProvider timeProvider)
{
    public async Task<Outcome<BoxView>> DetailsAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        Outcome<Membership> mine = await access.RequireAsync(caller, boxId, BoxRole.Athlete, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<BoxView>(mine.Error!.Value);
        }

        Box box = (await store.FindBoxAsync(boxId, cancellationToken))!;
        IReadOnlyList<BoxMember> members = await store.MembersOfAsync(boxId, cancellationToken);
        return Outcome.Success(new BoxView(box.Id, box.Name, mine.Value!.Role, members.Count, box.CreatedAt));
    }

    public async Task<Outcome<IReadOnlyList<MemberView>>> MembersAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        Outcome<Membership> mine = await access.RequireAsync(caller, boxId, BoxRole.Athlete, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<IReadOnlyList<MemberView>>(mine.Error!.Value);
        }

        bool showEmails = mine.Value!.CanAtLeast(BoxRole.Admin);
        IReadOnlyList<BoxMember> members = await store.MembersOfAsync(boxId, cancellationToken);
        return Outcome.Success<IReadOnlyList<MemberView>>([.. members
            .OrderByDescending(member => member.Membership.Role)
            .ThenBy(member => member.User.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(member => new MemberView(
                member.User.Id,
                member.User.DisplayName,
                showEmails ? member.User.Email.Value : null,
                member.Membership.Role,
                member.Membership.JoinedAt))]);
    }

    public async Task<Outcome<bool>> RenameAsync(Caller caller, Guid boxId, string? name, CancellationToken cancellationToken)
    {
        Outcome<Membership> mine = await access.RequireAsync(caller, boxId, BoxRole.Admin, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<bool>(mine.Error!.Value);
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > Box.MaximumNameLength)
        {
            return Outcome.Fail<bool>(AccountError.InvalidName);
        }

        Box box = (await store.FindBoxAsync(boxId, cancellationToken))!;
        box.Rename(name);
        Audit(caller, boxId, "box_renamed", null);
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    public async Task<Outcome<bool>> ChangeRoleAsync(Caller caller, Guid boxId, Guid userId, BoxRole role, CancellationToken cancellationToken)
    {
        Outcome<Membership> mine = await access.RequireAsync(caller, boxId, BoxRole.Admin, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<bool>(mine.Error!.Value);
        }

        if (!Enum.IsDefined(role))
        {
            return Outcome.Fail<bool>(AccountError.Forbidden);
        }

        Membership? target = await store.FindMembershipAsync(boxId, userId, cancellationToken);
        if (target is null)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        if (target.Role == BoxRole.Admin && role != BoxRole.Admin && await IsLastAdminAsync(boxId, cancellationToken))
        {
            return Outcome.Fail<bool>(AccountError.LastAdmin);
        }

        BoxRole before = target.Role;
        target.ChangeRole(role);
        Audit(caller, boxId, "role_changed", $"user {userId}: {before} -> {role}");
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>An admin removes someone, or anyone leaves the box by removing themselves. Their account stays: they may belong to other boxes.</summary>
    public async Task<Outcome<bool>> RemoveAsync(Caller caller, Guid boxId, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        bool leaving = userId == caller.UserId;
        Outcome<Membership> mine = await access.RequireAsync(caller, boxId, leaving ? BoxRole.Athlete : BoxRole.Admin, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<bool>(mine.Error!.Value);
        }

        Membership? target = leaving ? mine.Value : await store.FindMembershipAsync(boxId, userId, cancellationToken);
        if (target is null)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        if (target.Role == BoxRole.Admin && await IsLastAdminAsync(boxId, cancellationToken))
        {
            return Outcome.Fail<bool>(AccountError.LastAdmin);
        }

        store.Remove(target);
        Audit(caller, boxId, leaving ? "left_box" : "member_removed", $"user {userId}");
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    private async Task<bool> IsLastAdminAsync(Guid boxId, CancellationToken cancellationToken)
    {
        IReadOnlyList<BoxMember> members = await store.MembersOfAsync(boxId, cancellationToken);
        return members.Count(member => member.Membership.Role == BoxRole.Admin) <= 1;
    }

    private void Audit(Caller caller, Guid boxId, string action, string? detail)
        => store.Add(AuditEntry.Record(timeProvider.GetUtcNow(), action, caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, detail));
}
