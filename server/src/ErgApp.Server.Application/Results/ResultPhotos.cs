using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Application.Results;

/// <summary>
/// The photo of the monitor behind a result typed in by hand: its owner adds or replaces it; its owner and the coaches
/// of the box it is shared with can see it.
/// </summary>
public sealed class ResultPhotos(IResultStore results, ResultAccess access, BoxAccess boxes, TimeProvider timeProvider)
{
    public async Task<Outcome<bool>> SetAsync(Caller caller, Guid resultId, byte[] photo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(photo);
        Outcome<WorkoutResult> mine = await access.OwnAsync(caller, resultId, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<bool>(mine.Error!.Value);
        }

        if (mine.Value!.IsDecided)
        {
            return Outcome.Fail<bool>(AccountError.NotPending);
        }

        if (photo.Length is 0 or > ResultPhoto.MaximumBytes || PhotoCleaner.Clean(photo) is not var (contentType, content))
        {
            return Outcome.Fail<bool>(AccountError.InvalidPhoto);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        if (await results.FindPhotoAsync(resultId, cancellationToken) is ResultPhoto existing)
        {
            existing.Replace(contentType, content, now);
        }
        else
        {
            results.Add(ResultPhoto.Create(resultId, contentType, content, now));
            mine.Value!.PhotoAdded();
        }

        await results.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    public async Task<Outcome<ResultPhoto>> GetAsync(Caller caller, Guid resultId, CancellationToken cancellationToken)
    {
        Outcome<WorkoutResult> visible = await access.VisibleAsync(caller, resultId, cancellationToken);
        if (!visible.Succeeded)
        {
            return Outcome.Fail<ResultPhoto>(visible.Error!.Value);
        }

        WorkoutResult result = visible.Value!;
        if (result.UserId != caller.UserId)
        {
            Outcome<BoxCaller> coach = await boxes.RequireAsync(caller, result.BoxId!.Value, BoxPermissions.Coach, cancellationToken);
            if (!coach.Succeeded)
            {
                return Outcome.Fail<ResultPhoto>(coach.Error!.Value);
            }
        }

        ResultPhoto? photo = await results.FindPhotoAsync(resultId, cancellationToken);
        return photo is null ? Outcome.Fail<ResultPhoto>(AccountError.NotFound) : Outcome.Success(photo);
    }
}
