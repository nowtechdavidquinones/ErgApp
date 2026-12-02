using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Inbox;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Application.Results;

/// <summary>
/// «Me gusta» on a result: anyone who can see it (its box, its contest between friends) except its owner; once per
/// person, and liking again or taking back a like that is not there changes nothing.
/// </summary>
public sealed class ResultLikes(IResultStore results, ResultAccess access, NoticePoster notices, TimeProvider timeProvider)
{
    public async Task<Outcome<bool>> LikeAsync(Caller caller, Guid resultId, bool like, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Outcome<WorkoutResult> visible = await access.VisibleAsync(caller, resultId, cancellationToken);
        if (!visible.Succeeded)
        {
            return Outcome.Fail<bool>(visible.Error!.Value);
        }

        if (visible.Value!.UserId == caller.UserId)
        {
            return Outcome.Fail<bool>(AccountError.Forbidden);
        }

        ResultLike? existing = await results.FindLikeAsync(resultId, caller.UserId, cancellationToken);
        if (like && existing is null)
        {
            results.Add(ResultLike.By(resultId, caller.UserId, timeProvider.GetUtcNow()));
            await notices.LikedAsync(visible.Value, caller.UserId, cancellationToken);
        }
        else if (!like && existing is not null)
        {
            results.Remove(existing);
        }
        else
        {
            return Outcome.Success(true);
        }

        await results.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }
}
