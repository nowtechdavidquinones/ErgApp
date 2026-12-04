using System.Net.Http.Json;

using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Contests;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>Contests between friends.</summary>
public sealed partial class HttpCloudApi : ICloudContests
{
    public async Task<IReadOnlyList<CloudContest>> MyContestsAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        => await SendAsync<object, IReadOnlyList<ContestResponse>, IReadOnlyList<CloudContest>>(
            server, HttpMethod.Get, "v1/contests", accessToken, null, null, ContractsJsonContext.Default.IReadOnlyListContestResponse,
            contests => [.. contests.Select(WodPlanMapping.ToContest)], cancellationToken);

    public Task<CloudContest> SaveContestAsync(Uri server, string accessToken, Guid? contestId, ContestDraft draft, CancellationToken cancellationToken)
        => SendAsync(
            server, contestId is null ? HttpMethod.Post : HttpMethod.Put, contestId is null ? "v1/contests" : $"v1/contests/{contestId}", accessToken,
            WodPlanMapping.ToRequest(draft), ContractsJsonContext.Default.ContestRequest, ContractsJsonContext.Default.ContestResponse, WodPlanMapping.ToContest, cancellationToken);

    public Task DeleteContestAsync(Uri server, string accessToken, Guid contestId, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Delete, $"v1/contests/{contestId}", accessToken, null, cancellationToken);

    public Task<CloudContest> JoinContestAsync(Uri server, string accessToken, string code, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, "v1/contests/join", accessToken, new JoinContestRequest(code),
            ContractsJsonContext.Default.JoinContestRequest, ContractsJsonContext.Default.ContestResponse, WodPlanMapping.ToContest, cancellationToken);

    public Task<CloudContest> ShareWorkoutAsync(Uri server, string accessToken, Domain.Workouts.WorkoutPlan plan, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, "v1/contests/share", accessToken, WodPlanMapping.ToShareRequest(plan),
            ContractsJsonContext.Default.ShareWorkoutRequest, ContractsJsonContext.Default.ContestResponse, WodPlanMapping.ToContest, cancellationToken);

    public Task<CloudContest> RenewLinkAsync(Uri server, string accessToken, Guid contestId, CancellationToken cancellationToken)
        => SendAsync<object, ContestResponse, CloudContest>(
            server, HttpMethod.Post, $"v1/contests/{contestId}/link", accessToken, null, null, ContractsJsonContext.Default.ContestResponse, WodPlanMapping.ToContest, cancellationToken);

    public Task<CloudContest> JoinSharedAsync(Uri server, string accessToken, string invite, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, "v1/contests/join-shared", accessToken, new JoinSharedRequest(invite),
            ContractsJsonContext.Default.JoinSharedRequest, ContractsJsonContext.Default.ContestResponse, WodPlanMapping.ToContest, cancellationToken);

    public Task LeaveContestAsync(Uri server, string accessToken, Guid contestId, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, $"v1/contests/{contestId}/leave", accessToken, null, cancellationToken);

    public Task<CloudContestStanding> ContestStandingAsync(Uri server, string accessToken, Guid contestId, CancellationToken cancellationToken)
        => SendAsync<object, ContestRankingResponse, CloudContestStanding>(
            server, HttpMethod.Get, $"v1/contests/{contestId}/ranking", accessToken, null, null, ContractsJsonContext.Default.ContestRankingResponse,
            ranking => new CloudContestStanding(
                WodPlanMapping.ToContest(ranking.Contest),
                [.. ranking.Rows.Select(ToRow)],
                ranking.Mine is null ? null : ToRow(ranking.Mine),
                ranking.Waiting),
            cancellationToken);

    private static CloudRankingRow ToRow(ContestRankingRowResponse row) => new(
        row.Position,
        row.UserId,
        row.DisplayName,
        false,
        row.IsFinished,
        TimeSpan.FromMilliseconds(row.TotalTimeMs),
        row.CompletedSegments,
        row.PartialWork,
        row.TotalMeters,
        row.TotalCalories)
    {
        ResultId = row.ResultId,
        Likes = row.Likes,
        LikedByMe = row.LikedByMe,
    };
}
