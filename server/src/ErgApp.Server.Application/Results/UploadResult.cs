using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Application.Results;

/// <summary>
/// The app sends a result when a workout ends, or later if there was no connection. Always for the caller, never for
/// anyone else; shared only with a box they are active in. Sending the same id again returns the result already saved.
/// </summary>
public sealed class UploadResult(IResultStore results, ResultAccess access, BoxAccess boxes, TimeProvider timeProvider)
{
    public async Task<Outcome<UploadedResult>> ExecuteAsync(Caller caller, Guid resultId, Guid? boxId, ResultInput input, CancellationToken cancellationToken)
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

        if (boxId is Guid box)
        {
            Outcome<BoxCaller> member = await boxes.RequireAsync(caller, box, BoxPermissions.None, cancellationToken);
            if (!member.Succeeded)
            {
                return Outcome.Fail<UploadedResult>(member.Error!.Value);
            }
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        IReadOnlyList<string> problems = WorkoutResult.Problems(input, now);
        if (problems.Count > 0)
        {
            return Outcome.Fail<UploadedResult>(AccountError.InvalidResult, problems);
        }

        WorkoutResult result = WorkoutResult.Record(resultId, caller.UserId, boxId, input, now);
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
}

public sealed record UploadedResult(WorkoutResult Result, bool Created);
