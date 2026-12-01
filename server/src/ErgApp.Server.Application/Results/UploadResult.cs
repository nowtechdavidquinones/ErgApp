using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Results;

/// <summary>
/// The app sends a result when a workout ends, or later if there was no connection. Always for the caller, never for
/// anyone else; shared only with a box they are active in. Sending the same id again returns the result already saved.
/// </summary>
public sealed class UploadResult(IResultStore results, IWodStore wods, ResultAccess access, BoxAccess boxes, TimeProvider timeProvider)
{
    public async Task<Outcome<UploadedResult>> ExecuteAsync(
        Caller caller,
        Guid resultId,
        Guid? boxId,
        ResultInput input,
        CancellationToken cancellationToken,
        Guid? wodId = null)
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
        if (problems.Count == 0 && wodId is Guid wodToFollow)
        {
            problems.AddRange(await WodProblemsAsync(wodToFollow, sharedWith, input, cancellationToken));
        }

        if (problems.Count > 0)
        {
            return Outcome.Fail<UploadedResult>(AccountError.InvalidResult, problems);
        }

        WorkoutResult result = WorkoutResult.Record(resultId, caller.UserId, boxId, input, now, wodId);
        if (await results.TryAddAsync(result, cancellationToken))
        {
            return Outcome.Success(new UploadedResult(result, Created: true));
        }

        // The same result arrived twice at once: the other copy won.
        WorkoutResult? saved = await results.FindAsync(resultId, cancellationToken);
        return saved?.UserId == caller.UserId
            ? Outcome.Success(new UploadedResult(saved, Created: false))
            : Outcome.Fail<UploadedResult>(AccountError.ResultIdTaken);
    }

    /// <summary>A result for a WOD is shared with the WOD's box, follows its plan and was done on its day or the days after.</summary>
    private async Task<IReadOnlyList<string>> WodProblemsAsync(Guid wodId, Box? box, ResultInput input, CancellationToken cancellationToken)
    {
        Wod? wod = box is null ? null : await wods.FindAsync(wodId, cancellationToken);
        if (wod is null || wod.BoxId != box!.Id)
        {
            return ["wod"];
        }

        List<string> problems = [];
        if (!wod.IsFollowedBy(input))
        {
            problems.Add("wod_plan");
        }

        if (!wod.CountsOn(box.DayAt(input.StartedAt)))
        {
            problems.Add("wod_day");
        }

        return problems;
    }
}

public sealed record UploadedResult(WorkoutResult Result, bool Created);
