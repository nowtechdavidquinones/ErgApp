using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Platform;

/// <summary>
/// The check every platform action starts with, read from the database on every request: the caller is a platform
/// admin right now, not blocked and with their own password. To anyone else the platform does not exist (not found),
/// so a normal account cannot even tell these actions are there. Every action also needs a reason for the audit.
/// </summary>
public sealed class PlatformAccess(IAccountStore store)
{
    public const int MinimumReasonLength = 3;
    public const int MaximumReasonLength = AuditEntry.MaximumDetailLength - 60;

    public async Task<Outcome<UserAccount>> RequireAsync(Caller caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        UserAccount? user = await store.FindUserAsync(caller.UserId, cancellationToken);
        if (user is not { IsPlatformAdmin: true, IsBlocked: false })
        {
            return Outcome.Fail<UserAccount>(AccountError.NotFound);
        }

        return user.MustChangePassword ? Outcome.Fail<UserAccount>(AccountError.MustChangePassword) : Outcome.Success(user);
    }

    /// <summary>The reason trimmed, or null when it is missing, too short or too long.</summary>
    public static string? Reason(string? reason)
    {
        string why = (reason ?? string.Empty).Trim();
        return why.Length is < MinimumReasonLength or > MaximumReasonLength ? null : why;
    }
}
