using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging;

namespace ErgApp.Application.Cloud;

/// <summary>
/// A contest between friends as the app shows and runs it. Its workout is its creator's, read-only for everybody
/// else; empty when this version of the app cannot run it. <see cref="Code"/> is what friends type in to join.
/// </summary>
public sealed record CloudContest(
    Guid Id,
    string Code,
    string Title,
    string? Description,
    CloudWodAttempts Attempts,
    DateTimeOffset OpensAt,
    DateTimeOffset ClosesAt,
    bool IsMine,
    int MemberCount,
    WorkoutPlan? Plan,
    bool IsGlobal = false,
    bool IsMember = true)
{
    /// <summary>A shared workout: seven days, joined only through its link, which only its creator renews.</summary>
    public bool IsShared { get; init; }

    /// <summary>The link's letters, for its creator while it lets people in.</summary>
    public string? Invite { get; init; }

    public DateTimeOffset? InviteExpiresAt { get; init; }

    /// <summary>The link to send while it lets people in; none once it has run out, or for anyone but its creator.</summary>
    public Uri? LinkAt(Uri server, DateTimeOffset moment)
        => Invite is string invite && InviteExpiresAt is DateTimeOffset expires && moment < expires
            ? new Uri(server, $"s/{invite}")
            : null;

    public bool IsOpenAt(DateTimeOffset moment) => moment >= OpensAt && moment < ClosesAt;

    public bool IsClosedAt(DateTimeOffset moment) => moment >= ClosesAt;
}

/// <summary>The ranking among friends, the caller's own row when they have done it, and who has not yet.</summary>
public sealed record CloudContestStanding(CloudContest Contest, IReadOnlyList<CloudRankingRow> Rows, CloudRankingRow? Mine, IReadOnlyList<string> Waiting);

/// <summary>A contest as its creator sets it up: a workout of theirs, when it is open, and the rule for attempts.</summary>
public sealed record ContestDraft(string Title, string? Description, CloudWodAttempts Attempts, DateTimeOffset OpensAt, DateTimeOffset ClosesAt, WorkoutPlan Plan);

/// <summary>Contests between friends on the server.</summary>
public interface ICloudContests
{
    Task<IReadOnlyList<CloudContest>> MyContestsAsync(Uri server, string accessToken, CancellationToken cancellationToken);

    Task<CloudContest> SaveContestAsync(Uri server, string accessToken, Guid? contestId, ContestDraft draft, CancellationToken cancellationToken);

    Task DeleteContestAsync(Uri server, string accessToken, Guid contestId, CancellationToken cancellationToken);

    Task<CloudContest> JoinContestAsync(Uri server, string accessToken, string code, CancellationToken cancellationToken);

    /// <summary>Shares one of the athlete's workouts: a contest of seven days with a link for a day.</summary>
    Task<CloudContest> ShareWorkoutAsync(Uri server, string accessToken, WorkoutPlan plan, CancellationToken cancellationToken);

    /// <summary>A new link for a shared workout of the athlete's: the last one stops working.</summary>
    Task<CloudContest> RenewLinkAsync(Uri server, string accessToken, Guid contestId, CancellationToken cancellationToken);

    /// <summary>Joins a shared workout through the link someone sent.</summary>
    Task<CloudContest> JoinSharedAsync(Uri server, string accessToken, string invite, CancellationToken cancellationToken);

    Task LeaveContestAsync(Uri server, string accessToken, Guid contestId, CancellationToken cancellationToken);

    Task<CloudContestStanding> ContestStandingAsync(Uri server, string accessToken, Guid contestId, CancellationToken cancellationToken);
}

/// <summary>The last contests the phone got, so they can be seen and done without network.</summary>
public interface IContestCache
{
    Task SaveAsync(Guid userId, IReadOnlyList<CloudContest> contests, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudContest>> LoadAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>The athlete's contests: from the server when it answers, from the phone when it does not.</summary>
public sealed record ContestsNow(IReadOnlyList<CloudContest> Contests, bool FromPhone, CloudProblem Problem)
{
    public static readonly ContestsNow None = new([], false, CloudProblem.NotSignedIn);
}

/// <summary>Where the athlete stands in one contest: how many times the phone holds it done, and the ranking.</summary>
public sealed record ContestStandingNow(int DoneOnPhone, CloudContestStanding? Standing, CloudProblem Problem);

/// <summary>
/// Contests between friends for the athlete. Offline-first like the box's WODs: the list the server last gave is kept
/// on the phone, and a contest done without network counts as long as it was done while open. Creating, joining or
/// changing one needs the server, which decides who may.
/// </summary>
public sealed partial class FriendContests(
    CloudConnection cloud,
    ICloudContests api,
    IContestCache cache,
    ICompletedWorkoutRepository workouts,
    TimeProvider timeProvider,
    ILogger<FriendContests> logger)
{
    /// <summary>The contests still open or coming, and those closed recently, open ones first.</summary>
    public async Task<ContestsNow> LoadAsync(CancellationToken cancellationToken)
    {
        CloudSession? session = await cloud.ReadySessionAsync(cancellationToken);
        if (session?.Account is not CloudAccount account)
        {
            return ContestsNow.None;
        }

        try
        {
            IReadOnlyList<CloudContest> mine = await cloud.CallAsync((server, token, call) => api.MyContestsAsync(server, token, call), cancellationToken);
            await cache.SaveAsync(account.UserId, mine, cancellationToken);
            return new ContestsNow(Ordered(mine), false, CloudProblem.None);
        }
        catch (CloudSignedOutException signedOut)
        {
            return ContestsNow.None with { Problem = signedOut.Reason };
        }
        catch (CloudApiException exception)
        {
            LogFromPhone(logger, exception.Failure, exception.Code);
            IReadOnlyList<CloudContest> kept = await cache.LoadAsync(account.UserId, cancellationToken);
            return new ContestsNow(Ordered(kept), true, exception.Failure == CloudFailure.Unreachable ? CloudProblem.Unreachable : CloudProblem.Other);
        }
    }

    public async Task<ContestStandingNow> StandingAsync(CloudContest contest, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contest);
        IReadOnlyList<CompletedWorkout> all = await workouts.ListAsync(cancellationToken);
        int done = all.Count(workout => workout.Contest?.ContestId == contest.Id);
        CloudReply<CloudContestStanding> standing = await RunAsync((contests, server, token, call) => contests.ContestStandingAsync(server, token, contest.Id, call), cancellationToken);
        CloudProblem problem = standing.Succeeded ? CloudProblem.None
            : standing.Unreachable ? CloudProblem.Unreachable
            : standing.Code is "signed_out" ? CloudProblem.NotSignedIn
            : CloudProblem.Other;
        return new ContestStandingNow(done, standing.Value, problem);
    }

    public Task<CloudReply<T>> RunAsync<T>(Func<ICloudContests, Uri, string, CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        return CloudReplies.RunAsync(cloud, (server, token, call) => action(api, server, token, call), cancellationToken);
    }

    public Task<CloudReply<bool>> RunAsync(Func<ICloudContests, Uri, string, CancellationToken, Task> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        return CloudReplies.RunAsync(cloud, (server, token, call) => action(api, server, token, call), cancellationToken);
    }

    private List<CloudContest> Ordered(IReadOnlyList<CloudContest> contests)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        return [.. contests.OrderBy(contest => contest.IsClosedAt(now)).ThenBy(contest => contest.IsClosedAt(now) ? -contest.ClosesAt.ToUnixTimeSeconds() : contest.ClosesAt.ToUnixTimeSeconds())];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The contests come from the phone this time ({Failure} {Code}).")]
    private static partial void LogFromPhone(ILogger logger, CloudFailure failure, string? code);
}

/// <summary>
/// What may be shared by link: only the athlete's own workouts, never a WOD's, a contest's or a shared workout's (nor
/// a copy of one), so no ranking is ever opened on somebody else's workout.
/// </summary>
public static class WorkoutSharing
{
    public static bool CanShare(WorkoutPlan plan, CompletedWorkout? done = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return !plan.IsBorrowed && done?.DoneForLink is null;
    }
}
