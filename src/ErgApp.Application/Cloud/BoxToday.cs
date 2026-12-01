using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;

using Microsoft.Extensions.Logging;

namespace ErgApp.Application.Cloud;

/// <summary>What the athlete's box has open now. From the server when it answers, from the phone when it does not.</summary>
public sealed record WodsToday(Guid? BoxId, string? BoxName, IReadOnlyList<CloudWod> Wods, bool FromPhone, CloudProblem Problem)
{
    public static readonly WodsToday None = new(null, null, [], false, CloudProblem.NotSignedIn);
}

/// <summary>Where the athlete stands with one WOD, from what the phone holds and what the server last said.</summary>
public sealed record WodStanding(int DoneOnPhone, CloudWodStanding? Ranking, CloudProblem Problem);

/// <summary>
/// The box's WODs for the athlete. Offline-first: the list the server last gave is kept on the phone and still shown
/// (only those open by the phone's clock), and a WOD done without network counts as long as it was done while open.
/// </summary>
public sealed partial class BoxToday(
    CloudConnection cloud,
    ICloudWods api,
    IWodCache cache,
    ICompletedWorkoutRepository workouts,
    TimeProvider timeProvider,
    ILogger<BoxToday> logger)
{
    public async Task<WodsToday> LoadAsync(CancellationToken cancellationToken)
    {
        CloudSession? session = await cloud.ReadySessionAsync(cancellationToken);
        CloudBox? box = session?.Account?.Boxes.FirstOrDefault(candidate => !candidate.IsSuspended);
        if (box is null)
        {
            return session is null ? WodsToday.None : new WodsToday(null, null, [], false, CloudProblem.None);
        }

        try
        {
            IReadOnlyList<CloudWod> open = await cloud.CallAsync((server, token, call) => api.OpenAsync(server, token, box.BoxId, call), cancellationToken);
            await cache.SaveAsync(box.BoxId, open, cancellationToken);
            return new WodsToday(box.BoxId, box.Name, open, false, CloudProblem.None);
        }
        catch (CloudSignedOutException signedOut)
        {
            return WodsToday.None with { Problem = signedOut.Reason };
        }
        catch (CloudApiException exception)
        {
            LogFromPhone(logger, exception.Failure, exception.Code);
            DateTimeOffset now = timeProvider.GetUtcNow();
            IReadOnlyList<CloudWod> kept = await cache.LoadAsync(box.BoxId, cancellationToken);
            return new WodsToday(
                box.BoxId,
                box.Name,
                [.. kept.Where(wod => wod.IsOpenAt(now))],
                true,
                exception.Failure == CloudFailure.Unreachable ? CloudProblem.Unreachable : CloudProblem.Other);
        }
    }

    /// <summary>How many times the phone holds it done, and the ranking when the server answers.</summary>
    public async Task<WodStanding> StandingAsync(CloudWod wod, CloudRankingFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wod);
        IReadOnlyList<CompletedWorkout> all = await workouts.ListAsync(cancellationToken);
        int done = all.Count(workout => workout.Wod?.WodId == wod.Id);
        try
        {
            CloudWodStanding ranking = await cloud.CallAsync((server, token, call) => api.RankingAsync(server, token, wod.BoxId, wod.Id, filter, call), cancellationToken);
            return new WodStanding(done, ranking, CloudProblem.None);
        }
        catch (CloudSignedOutException signedOut)
        {
            return new WodStanding(done, null, signedOut.Reason);
        }
        catch (CloudApiException exception)
        {
            return new WodStanding(done, null, exception.Failure == CloudFailure.Unreachable ? CloudProblem.Unreachable : CloudProblem.Other);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The box's WODs come from the phone this time ({Failure} {Code}).")]
    private static partial void LogFromPhone(ILogger logger, CloudFailure failure, string? code);
}
