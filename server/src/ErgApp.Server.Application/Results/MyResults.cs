using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Application.Results;

/// <summary>My results: the list, one in detail, sharing it with a box or not, and deleting it.</summary>
public sealed class MyResults(IResultStore results, ResultAccess access, BoxAccess boxes)
{
    public const int LargestPage = 100;

    public async Task<Outcome<IReadOnlyList<WorkoutResult>>> ListAsync(Caller caller, DateTimeOffset? before, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<IReadOnlyList<WorkoutResult>>(problem);
        }

        return Outcome.Success(await results.OfUserAsync(caller.UserId, before, Math.Clamp(take, 1, LargestPage), cancellationToken));
    }

    /// <summary>Mine with their segments, newest first: a new phone brings the history it does not have.</summary>
    public async Task<Outcome<IReadOnlyList<WorkoutResult>>> ListWithSegmentsAsync(Caller caller, DateTimeOffset? before, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<IReadOnlyList<WorkoutResult>>(problem);
        }

        return Outcome.Success(await results.OfUserWithSegmentsAsync(caller.UserId, before, Math.Clamp(take, 1, LargestPage), cancellationToken));
    }

    /// <summary>Mine, or shared with a box I am active in.</summary>
    public Task<Outcome<WorkoutResult>> DetailsAsync(Caller caller, Guid resultId, CancellationToken cancellationToken)
        => access.VisibleAsync(caller, resultId, cancellationToken);

    public async Task<Outcome<bool>> ShareAsync(Caller caller, Guid resultId, Guid? boxId, CancellationToken cancellationToken)
    {
        Outcome<WorkoutResult> mine = await access.OwnAsync(caller, resultId, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<bool>(mine.Error!.Value);
        }

        if (boxId is Guid box)
        {
            Outcome<BoxCaller> member = await boxes.RequireAsync(caller, box, BoxPermissions.None, cancellationToken);
            if (!member.Succeeded)
            {
                return Outcome.Fail<bool>(member.Error!.Value);
            }
        }

        if (mine.Value!.BoxId != boxId)
        {
            mine.Value.ShareWith(boxId);
            await results.SaveChangesAsync(cancellationToken);
        }

        return Outcome.Success(true);
    }

    public async Task<Outcome<bool>> DeleteAsync(Caller caller, Guid resultId, CancellationToken cancellationToken)
    {
        Outcome<WorkoutResult> mine = await access.OwnAsync(caller, resultId, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<bool>(mine.Error!.Value);
        }

        results.Remove(mine.Value!);
        await results.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>Keeps my result out of every ranking, or shows it again; it stays mine and in my history.</summary>
    public async Task<Outcome<bool>> HideAsync(Caller caller, Guid resultId, bool hidden, CancellationToken cancellationToken)
    {
        Outcome<WorkoutResult> mine = await access.OwnAsync(caller, resultId, cancellationToken);
        if (!mine.Succeeded)
        {
            return Outcome.Fail<bool>(mine.Error!.Value);
        }

        if (mine.Value!.IsHidden != hidden)
        {
            mine.Value.Hide(hidden);
            await results.SaveChangesAsync(cancellationToken);
        }

        return Outcome.Success(true);
    }
}
