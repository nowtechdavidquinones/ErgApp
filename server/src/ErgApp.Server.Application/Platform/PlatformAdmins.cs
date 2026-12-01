using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Platform;

/// <summary>
/// Who is a platform admin. A platform admin can make an existing account one or stop someone else being one, always
/// with a reason; nobody can do it to themselves, and the platform is never left without one.
/// </summary>
public sealed class PlatformAdmins(IAccountStore store, PlatformAccess access, TimeProvider timeProvider)
{
    public async Task<Outcome<IReadOnlyList<PlatformAdminView>>> ListAsync(Caller caller, CancellationToken cancellationToken)
    {
        Outcome<UserAccount> admin = await access.RequireAsync(caller, cancellationToken);
        if (!admin.Succeeded)
        {
            return Outcome.Fail<IReadOnlyList<PlatformAdminView>>(admin.Error!.Value);
        }

        IReadOnlyList<UserAccount> admins = await store.PlatformAdminsAsync(cancellationToken);
        return Outcome.Success<IReadOnlyList<PlatformAdminView>>([.. admins
            .OrderBy(user => user.Email.Value, StringComparer.Ordinal)
            .Select(user => new PlatformAdminView(user.Id, user.Email.Value, user.DisplayName))]);
    }

    public async Task<Outcome<bool>> GrantAsync(Caller caller, string? email, string? reason, CancellationToken cancellationToken)
    {
        Outcome<string> allowed = await AllowedAsync(caller, reason, cancellationToken);
        if (!allowed.Succeeded)
        {
            return Outcome.Fail<bool>(allowed.Error!.Value);
        }

        UserAccount? user = EmailAddress.TryCreate(email, out EmailAddress? address) ? await store.FindUserByEmailAsync(address!, cancellationToken) : null;
        if (user is null)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        if (user.IsBlocked || user.Id == caller.UserId)
        {
            return Outcome.Fail<bool>(AccountError.Forbidden);
        }

        user.MakePlatformAdmin();
        store.Add(AuditEntry.Record(timeProvider.GetUtcNow(), "platform_admin_granted", caller.UserId, null, caller.Client.IpAddress, caller.Client.Device, $"user {user.Id}: {allowed.Value}"));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    public async Task<Outcome<bool>> RevokeAsync(Caller caller, Guid userId, string? reason, CancellationToken cancellationToken)
    {
        Outcome<string> allowed = await AllowedAsync(caller, reason, cancellationToken);
        if (!allowed.Succeeded)
        {
            return Outcome.Fail<bool>(allowed.Error!.Value);
        }

        UserAccount? user = await store.FindUserAsync(userId, cancellationToken);
        if (user is not { IsPlatformAdmin: true })
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        if (user.Id == caller.UserId)
        {
            return Outcome.Fail<bool>(AccountError.Forbidden);
        }

        if ((await store.PlatformAdminsAsync(cancellationToken)).Count <= 1)
        {
            return Outcome.Fail<bool>(AccountError.LastPlatformAdmin);
        }

        user.RevokePlatformAdmin();
        store.Add(AuditEntry.Record(timeProvider.GetUtcNow(), "platform_admin_revoked", caller.UserId, null, caller.Client.IpAddress, caller.Client.Device, $"user {user.Id}: {allowed.Value}"));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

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

public sealed record PlatformAdminView(Guid Id, string Email, string DisplayName);
