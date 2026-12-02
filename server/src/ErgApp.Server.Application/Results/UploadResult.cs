using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Inbox;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Contests;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Results;

/// <summary>
/// The app sends a result when a workout ends, or later if there was no connection. Always for the caller, never for
/// anyone else; shared only with a box they are active in. Sending the same id again returns the result already saved.
/// </summary>
public sealed class UploadResult(IResultStore results, IWodStore wods, IContestStore contests, ResultAccess access, BoxAccess boxes, NoticePoster notices, DeviceKeys deviceKeys, TimeProvider timeProvider)
{
    public async Task<Outcome<UploadedResult>> ExecuteAsync(
        Caller caller,
        Guid resultId,
        Guid? boxId,
        ResultInput input,
        CancellationToken cancellationToken,
        Guid? wodId = null,
        Guid? contestId = null,
        ResultSignature? signature = null)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<UploadedResult>(problem);
        }

        if (resultId == Guid.Empty)
        {
            return Outcome.Fail<UploadedResult>(AccountError.InvalidResult, ["id"]);
        }

        if (await results.FindAsync(resultId, cancellationToken) is WorkoutResult existing)
        {
            return existing.UserId == caller.UserId
                ? Outcome.Success(new UploadedResult(existing, Created: false))
                : Outcome.Fail<UploadedResult>(AccountError.ResultIdTaken);
        }

        Box? sharedWith = null;
        if (boxId is Guid box)
        {
            Outcome<BoxCaller> member = await boxes.RequireAsync(caller, box, BoxPermissions.None, cancellationToken);
            if (!member.Succeeded)
            {
                return Outcome.Fail<UploadedResult>(member.Error!.Value);
            }

            sharedWith = member.Value!.Box;
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        List<string> problems = [.. WorkoutResult.Problems(input, now)];
        bool brokeRateCap = false;
        if (problems.Count == 0 && wodId is Guid wodToFollow)
        {
            (IReadOnlyList<string> wodProblems, Wod? wod) = await WodProblemsAsync(wodToFollow, sharedWith, input, cancellationToken);
            problems.AddRange(wodProblems);
            brokeRateCap |= wod?.IsBrokenBy(input) == true;
        }

        if (problems.Count == 0 && contestId is Guid contestToFollow)
        {
            (IReadOnlyList<string> contestProblems, Contest? contest) = await ContestProblemsAsync(contestToFollow, caller.UserId, input, cancellationToken);
            problems.AddRange(contestProblems);
            brokeRateCap |= contest?.IsBrokenBy(input) == true;
        }

        if (problems.Count > 0)
        {
            return Outcome.Fail<UploadedResult>(AccountError.InvalidResult, problems);
        }

        ResultSigning signing = await deviceKeys.SigningOfAsync(caller, signature, cancellationToken);
        WorkoutResult result = WorkoutResult.Record(resultId, caller.UserId, boxId, input, now, wodId, contestId, signing, brokeRateCap);
        if (await results.TryAddAsync(result, cancellationToken))
        {
            if (result.WodId is not null && result.CountsInBox)
            {
                await notices.CountedForWodAsync(result, cancellationToken);
                await results.SaveChangesAsync(cancellationToken);
            }

            return Outcome.Success(new UploadedResult(result, Created: true));
        }

        // The same result arrived twice at once: the other copy won.
        WorkoutResult? saved = await results.FindAsync(resultId, cancellationToken);
        return saved?.UserId == caller.UserId
            ? Outcome.Success(new UploadedResult(saved, Created: false))
            : Outcome.Fail<UploadedResult>(AccountError.ResultIdTaken);
    }

    /// <summary>
    /// A result for a WOD is shared with the WOD's box, follows its plan and was started while the WOD was open; typed
    /// in by hand, only for a single piece on one machine (and then it waits for a coach).
    /// </summary>
    private async Task<(IReadOnlyList<string> Problems, Wod? Wod)> WodProblemsAsync(Guid wodId, Box? box, ResultInput input, CancellationToken cancellationToken)
    {
        Wod? wod = box is null ? null : await wods.FindAsync(wodId, cancellationToken);
        if (wod is null || wod.BoxId != box!.Id)
        {
            return (["wod"], null);
        }

        List<string> problems = [];
        if (!wod.IsFollowedBy(input))
        {
            problems.Add("wod_plan");
        }

        if (input.Origin != ResultOrigin.Monitor && !wod.TakesTypedResults)
        {
            problems.Add("wod_manual");
        }

        if (!wod.IsOpenAt(input.StartedAt))
        {
            problems.Add("wod_closed");
        }

        return (problems, wod);
    }

    /// <summary>
    /// A result for a contest between friends is done by someone in it, read from the monitor (nobody approves a
    /// typed-in one between friends), follows its workout and was started while it was open.
    /// </summary>
    private async Task<(IReadOnlyList<string> Problems, Contest? Contest)> ContestProblemsAsync(Guid contestId, Guid userId, ResultInput input, CancellationToken cancellationToken)
    {
        Contest? contest = await contests.FindAsync(contestId, cancellationToken);
        if (contest is null || !contest.HasMember(userId))
        {
            return (["contest"], null);
        }

        List<string> problems = [];
        if (input.Origin != ResultOrigin.Monitor)
        {
            problems.Add("contest_manual");
        }

        if (!contest.IsFollowedBy(input))
        {
            problems.Add("contest_plan");
        }

        if (!contest.IsOpenAt(input.StartedAt))
        {
            problems.Add("contest_closed");
        }

        return (problems, contest);
    }
}

public sealed record UploadedResult(WorkoutResult Result, bool Created);
