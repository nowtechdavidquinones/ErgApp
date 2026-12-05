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
    /// <summary>The box's results, newest first; with <paramref name="athleteId"/>, one athlete's history in the box (only what they shared with it).</summary>
    public async Task<Outcome<IReadOnlyList<BoxResult>>> ListAsync(Caller caller, Guid boxId, BoxResultFilter filter, DateTimeOffset? before, int take, CancellationToken cancellationToken, Guid? athleteId = null)
    {
        Outcome<BoxCaller> coach = await boxes.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<IReadOnlyList<BoxResult>>(coach.Error!.Value);
        }

        return Outcome.Success(await results.OfBoxAsync(boxId, filter, before, Math.Clamp(take, 1, MyResults.LargestPage), cancellationToken, athleteId));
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

    /// <summary>
    /// A coach takes a result out of everything in the box because it is wrong (results are never edited: its athlete
    /// types in the right one by hand), or puts it back. Never their own.
    /// </summary>
    public async Task<Outcome<bool>> ArchiveAsync(Caller caller, Guid boxId, Guid resultId, bool archived, CancellationToken cancellationToken)
    {
        Outcome<WorkoutResult> found = await CoachResultAsync(caller, boxId, resultId, cancellationToken);
        if (!found.Succeeded)
        {
            return Outcome.Fail<bool>(found.Error!.Value);
        }

        WorkoutResult result = found.Value!;
        DateTimeOffset now = timeProvider.GetUtcNow();
        if (!result.Archive(archived, caller.UserId, now))
        {
            return Outcome.Success(false);
        }

        accounts.Add(AuditEntry.Record(now, archived ? "result_archived" : "result_restored", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"result {resultId}"));
        if (archived)
        {
            notices.Archived(result, caller.UserId);
        }

        await results.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>
    /// A coach gives a result to the box's athlete who actually did it (in class, on someone else's phone). Never their
    /// own, only to an active member of the box, and never one done for a contest between friends. Both athletes are told.
    /// </summary>
    public async Task<Outcome<bool>> TransferAsync(Caller caller, Guid boxId, Guid resultId, Guid athleteId, CancellationToken cancellationToken)
    {
        Outcome<WorkoutResult> found = await CoachResultAsync(caller, boxId, resultId, cancellationToken);
        if (!found.Succeeded)
        {
            return Outcome.Fail<bool>(found.Error!.Value);
        }

        Membership? membership = await accounts.FindMembershipAsync(boxId, athleteId, cancellationToken);
        UserAccount? athlete = membership is null ? null : await accounts.FindUserAsync(athleteId, cancellationToken);
        if (membership is not { IsSuspended: false } || athlete is not { IsBlocked: false })
        {
            return Outcome.Fail<bool>(AccountError.InvalidResult, ["athlete"]);
        }

        WorkoutResult result = found.Value!;
        Guid previousOwner = result.UserId;
        DateTimeOffset now = timeProvider.GetUtcNow();
        if (!result.TransferTo(athleteId, caller.UserId, now))
        {
            return Outcome.Fail<bool>(AccountError.InvalidResult, [result.ContestId is null ? "athlete" : "contest"]);
        }

        accounts.Add(AuditEntry.Record(now, "result_transferred", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"result {resultId} from {previousOwner} to {athleteId}"));
        notices.Transferred(result, previousOwner, caller.UserId);
        await results.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>A result of the box for one of its coaches to act on: never their own.</summary>
    private async Task<Outcome<WorkoutResult>> CoachResultAsync(Caller caller, Guid boxId, Guid resultId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await boxes.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<WorkoutResult>(coach.Error!.Value);
        }

        WorkoutResult? result = await results.FindAsync(resultId, cancellationToken);
        if (result is null || result.BoxId != boxId)
        {
            return Outcome.Fail<WorkoutResult>(AccountError.NotFound);
        }

        return result.UserId == caller.UserId ? Outcome.Fail<WorkoutResult>(AccountError.Forbidden) : Outcome.Success(result);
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

        // The photo was only there for this decision: once made, it leaves the server (the athlete keeps theirs).
        if (await results.FindPhotoAsync(resultId, cancellationToken) is ResultPhoto photo)
        {
            results.Remove(photo);
            result.PhotoRemoved();
        }
        if (approve)
        {
            await notices.CountedForWodAsync(result, cancellationToken);
        }

        await results.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }
}
