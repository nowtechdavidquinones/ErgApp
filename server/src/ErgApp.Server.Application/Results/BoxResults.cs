using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Inbox;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Application.Results;

/// <summary>
/// The results shared with a box, for its coaches (the list has the hidden ones too; athletes see others' results
/// through the rankings); a coach approves or rejects the ones typed in by hand, never their own.
/// </summary>
public sealed class BoxResults(IResultStore results, IAccountStore accounts, BoxAccess boxes, NoticePoster notices, TimeProvider timeProvider)
{
    public async Task<Outcome<IReadOnlyList<BoxResult>>> ListAsync(Caller caller, Guid boxId, BoxResultFilter filter, DateTimeOffset? before, int take, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await boxes.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<IReadOnlyList<BoxResult>>(coach.Error!.Value);
        }

        return Outcome.Success(await results.OfBoxAsync(boxId, filter, before, Math.Clamp(take, 1, MyResults.LargestPage), cancellationToken));
    }

    /// <summary>
    /// A coach decides on a result that looked wrong: fine (it stays, no longer flagged) or out of the box's rankings
    /// (disqualified, with a note for its athlete). Never their own.
    /// </summary>
    public async Task<Outcome<bool>> JudgeAsync(Caller caller, Guid boxId, Guid resultId, bool valid, string? note, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await boxes.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<bool>(coach.Error!.Value);
        }

        WorkoutResult? result = await results.FindAsync(resultId, cancellationToken);
        if (result is null || result.BoxId != boxId)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        if (result.UserId == caller.UserId)
        {
            return Outcome.Fail<bool>(AccountError.Forbidden);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        bool wasOut = result.Review == ResultReview.Disqualified;
        if (!result.Judge(valid, caller.UserId, note, now))
        {
            return Outcome.Fail<bool>(AccountError.InvalidResult, ["verdict"]);
        }

        accounts.Add(AuditEntry.Record(now, valid ? "result_validated" : "result_disqualified", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"result {resultId}"));
        if (!valid && !wasOut)
        {
            notices.Reviewed(result, caller.UserId, approved: false);
        }

        await results.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    public async Task<Outcome<bool>> ReviewAsync(Caller caller, Guid boxId, Guid resultId, bool approve, string? note, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await boxes.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<bool>(coach.Error!.Value);
        }

        WorkoutResult? result = await results.FindAsync(resultId, cancellationToken);
        if (result is null || result.BoxId != boxId)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        if (result.UserId == caller.UserId)
        {
            return Outcome.Fail<bool>(AccountError.Forbidden);
        }

        if (note?.Trim().Length > WorkoutResult.MaximumNoteLength)
        {
            return Outcome.Fail<bool>(AccountError.InvalidResult, ["note"]);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        if (!result.Decide(approve, caller.UserId, note, now))
        {
            return Outcome.Fail<bool>(AccountError.NotPending);
        }

        accounts.Add(AuditEntry.Record(now, approve ? "result_approved" : "result_rejected", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"result {resultId}"));
        notices.Reviewed(result, caller.UserId, approve);
        if (approve)
        {
            await notices.CountedForWodAsync(result, cancellationToken);
        }

        await results.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }
}
