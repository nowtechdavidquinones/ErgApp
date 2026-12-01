using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Application.Results;

/// <summary>
/// Who may see a result: its owner, the active members of the box it is shared with, and those in the contest between
/// friends it was done for. A result its owner hid, or one for a WOD whose ranking is still hidden, only its owner and
/// the box's coaches see. To anyone else it does not exist. Only its owner may change it.
/// </summary>
public sealed class ResultAccess(IAccountStore accounts, IResultStore results, BoxAccess boxes, IContestStore contests, IWodStore wods, TimeProvider timeProvider)
{
    /// <summary>The caller exists and has replaced their temporary password.</summary>
    public async Task<AccountError?> CallerProblemAsync(Caller caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        UserAccount? user = await accounts.FindUserAsync(caller.UserId, cancellationToken);
        return user is null ? AccountError.NotFound : user.MustChangePassword ? AccountError.MustChangePassword : null;
    }

    public async Task<Outcome<WorkoutResult>> VisibleAsync(Caller caller, Guid resultId, CancellationToken cancellationToken)
    {
        if (await CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<WorkoutResult>(problem);
        }

        WorkoutResult? result = await results.FindAsync(resultId, cancellationToken);
        if (result is null)
        {
            return Outcome.Fail<WorkoutResult>(AccountError.NotFound);
        }

        if (result.UserId == caller.UserId)
        {
            return Outcome.Success(result);
        }

        if (!result.IsHidden && result.ContestId is Guid contestId && (await contests.FindAsync(contestId, cancellationToken))?.HasMember(caller.UserId) == true)
        {
            return Outcome.Success(result);
        }

        if (result.BoxId is not Guid boxId)
        {
            return Outcome.Fail<WorkoutResult>(AccountError.NotFound);
        }

        Outcome<BoxCaller> member = await boxes.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<WorkoutResult>(member.Error!.Value);
        }

        if (member.Value!.Membership.Has(BoxPermissions.Coach))
        {
            return Outcome.Success(result);
        }

        return result.IsHidden || await RankingHiddenAsync(result, cancellationToken)
            ? Outcome.Fail<WorkoutResult>(AccountError.NotFound)
            : Outcome.Success(result);
    }

    /// <summary>Done for a WOD whose ranking athletes cannot see yet.</summary>
    private async Task<bool> RankingHiddenAsync(WorkoutResult result, CancellationToken cancellationToken)
        => result.WodId is Guid wodId && (await wods.FindAsync(wodId, cancellationToken))?.RankingHiddenAt(timeProvider.GetUtcNow()) == true;

    /// <summary>Visible and the caller's own; someone who can see it but does not own it is forbidden.</summary>
    public async Task<Outcome<WorkoutResult>> OwnAsync(Caller caller, Guid resultId, CancellationToken cancellationToken)
    {
        Outcome<WorkoutResult> visible = await VisibleAsync(caller, resultId, cancellationToken);
        if (!visible.Succeeded)
        {
            return visible;
        }

        return visible.Value!.UserId == caller.UserId ? visible : Outcome.Fail<WorkoutResult>(AccountError.Forbidden);
    }
}
