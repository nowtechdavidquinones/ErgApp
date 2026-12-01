using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Platform;

/// <summary>
/// The boxes as the platform admin sees them: name, how many people, who manages each one and whether it is
/// suspended; never their WODs, results or members' details. They create boxes, give a box a manager when it has lost
/// every one, and suspend or reactivate a box. Each action with a reason that goes to the audit.
/// </summary>
public sealed class PlatformBoxes(
    IAccountStore store,
    PlatformAccess access,
    CreateBoxWithManager createBox,
    IPasswordHasher hasher,
    ITemporaryPasswords temporaryPasswords,
    TimeProvider timeProvider)
{
    public async Task<Outcome<IReadOnlyList<PlatformBoxView>>> ListAsync(Caller caller, CancellationToken cancellationToken)
    {
        Outcome<UserAccount> admin = await access.RequireAsync(caller, cancellationToken);
        if (!admin.Succeeded)
        {
            return Outcome.Fail<IReadOnlyList<PlatformBoxView>>(admin.Error!.Value);
        }

        List<PlatformBoxView> views = [];
        foreach (Box box in await store.BoxesAsync(cancellationToken))
        {
            IReadOnlyList<BoxMember> members = await store.MembersOfAsync(box.Id, cancellationToken);
            views.Add(new PlatformBoxView(
                box.Id,
                box.Name,
                members.Count,
                [.. members.Where(member => member.Membership.IsActiveManager).Select(member => member.User.Email.Value).Order(StringComparer.Ordinal)],
                box.IsSuspended,
                box.CreatedAt));
        }

        return Outcome.Success<IReadOnlyList<PlatformBoxView>>([.. views.OrderBy(view => view.Name, StringComparer.CurrentCultureIgnoreCase)]);
    }

    public async Task<Outcome<CreatedBox>> CreateAsync(Caller caller, string? name, string? managerEmail, string? managerName, string? reason, CancellationToken cancellationToken)
    {
        Outcome<string> allowed = await AllowedAsync(caller, reason, cancellationToken);
        if (!allowed.Succeeded)
        {
            return Outcome.Fail<CreatedBox>(allowed.Error!.Value);
        }

        return await createBox.ExecuteAsync(name, managerEmail, managerName, caller.UserId, $"by the platform admin: {allowed.Value}", cancellationToken);
    }

    /// <summary>
    /// Rescue for a box that has nobody left who can manage it: that person gets the manage permission (joining the box
    /// if needed, with a new account when they have none). Never a platform admin, so this is no way into a box.
    /// </summary>
    public async Task<Outcome<NewOrExisting>> AssignManagerAsync(Caller caller, Guid boxId, string? email, string? name, string? reason, CancellationToken cancellationToken)
    {
        Outcome<string> allowed = await AllowedAsync(caller, reason, cancellationToken);
        if (!allowed.Succeeded)
        {
            return Outcome.Fail<NewOrExisting>(allowed.Error!.Value);
        }

        if (await store.FindBoxAsync(boxId, cancellationToken) is null)
        {
            return Outcome.Fail<NewOrExisting>(AccountError.NotFound);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        Outcome<NewOrExisting> person = await NewOrExistingAccount.FindOrCreateAsync(store, hasher, temporaryPasswords, email, name, now, cancellationToken);
        if (!person.Succeeded)
        {
            return person;
        }

        UserAccount account = person.Value!.Account;
        if (account.IsPlatformAdmin || account.Id == caller.UserId)
        {
            return Outcome.Fail<NewOrExisting>(AccountError.Forbidden);
        }

        Membership? membership = await store.FindMembershipAsync(boxId, account.Id, cancellationToken);
        if (membership is null)
        {
            store.Add(Membership.Join(boxId, account.Id, BoxPermissions.Manage, now));
        }
        else
        {
            membership.ChangePermissions(membership.Permissions | BoxPermissions.Manage);
            membership.Reactivate();
        }

        store.Add(AuditEntry.Record(now, "manager_assigned_by_platform", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"user {account.Id}: {allowed.Value}"));
        await store.SaveChangesAsync(cancellationToken);
        return person;
    }

    public Task<Outcome<bool>> SuspendAsync(Caller caller, Guid boxId, string? reason, CancellationToken cancellationToken)
        => ChangeAsync(caller, boxId, reason, "box_suspended", box => box.Suspend(timeProvider.GetUtcNow()), cancellationToken);

    public Task<Outcome<bool>> ReactivateAsync(Caller caller, Guid boxId, string? reason, CancellationToken cancellationToken)
        => ChangeAsync(caller, boxId, reason, "box_reactivated", box => box.Reactivate(), cancellationToken);

    private async Task<Outcome<bool>> ChangeAsync(Caller caller, Guid boxId, string? reason, string action, Action<Box> change, CancellationToken cancellationToken)
    {
        Outcome<string> allowed = await AllowedAsync(caller, reason, cancellationToken);
        if (!allowed.Succeeded)
        {
            return Outcome.Fail<bool>(allowed.Error!.Value);
        }

        Box? box = await store.FindBoxAsync(boxId, cancellationToken);
        if (box is null)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        change(box);
        store.Add(AuditEntry.Record(timeProvider.GetUtcNow(), action, caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, allowed.Value));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>The caller is a platform admin and gave a reason; the reason is the value.</summary>
    private async Task<Outcome<string>> AllowedAsync(Caller caller, string? reason, CancellationToken cancellationToken)
    {
        Outcome<UserAccount> admin = await access.RequireAsync(caller, cancellationToken);
        if (!admin.Succeeded)
        {
            return Outcome.Fail<string>(admin.Error!.Value);
        }

        string? why = PlatformAccess.Reason(reason);
        return why is null ? Outcome.Fail<string>(AccountError.ReasonRequired) : Outcome.Success(why);
    }
}

/// <summary>A box as the platform admin sees it: who to talk to, not what happens inside.</summary>
public sealed record PlatformBoxView(Guid Id, string Name, int MemberCount, IReadOnlyList<string> ManagerEmails, bool IsSuspended, DateTimeOffset CreatedAt);
