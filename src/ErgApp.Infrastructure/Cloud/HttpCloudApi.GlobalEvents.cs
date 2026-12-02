using System.Net.Http.Json;

using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.GlobalEvents;
using ErgApp.Contracts.V1.Platform;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>The platform's WODs and challenges for every box.</summary>
public sealed partial class HttpCloudApi
{
    public Task<CloudGlobalEvents> GlobalEventsAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        => SendAsync<object, GlobalEventsResponse, CloudGlobalEvents>(
            server, HttpMethod.Get, "v1/global", accessToken, null, null, ContractsJsonContext.Default.GlobalEventsResponse,
            events => new CloudGlobalEvents([.. events.Wods.Select(WodPlanMapping.ToContest)], [.. events.Challenges.Select(ToChallenge)]), cancellationToken);

    public Task<CloudContest> JoinGlobalWodAsync(Uri server, string accessToken, Guid contestId, CancellationToken cancellationToken)
        => SendAsync<object, Contracts.V1.Contests.ContestResponse, CloudContest>(
            server, HttpMethod.Post, $"v1/global/wods/{contestId}/join", accessToken, null, null, ContractsJsonContext.Default.ContestResponse, WodPlanMapping.ToContest, cancellationToken);

    public Task JoinGlobalChallengeAsync(Uri server, string accessToken, Guid challengeId, bool join, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, $"v1/global/challenges/{challengeId}/{(join ? "join" : "leave")}", accessToken, null, cancellationToken);

    public Task<CloudContest> SaveGlobalWodAsync(Uri server, string accessToken, Guid? contestId, ContestDraft draft, string reason, CancellationToken cancellationToken)
        => SendAsync(
            server, contestId is null ? HttpMethod.Post : HttpMethod.Put, contestId is null ? "v1/platform/global/wods" : $"v1/platform/global/wods/{contestId}", accessToken,
            new GlobalWodRequest(WodPlanMapping.ToRequest(draft), reason), ContractsJsonContext.Default.GlobalWodRequest, ContractsJsonContext.Default.ContestResponse, WodPlanMapping.ToContest, cancellationToken);

    public Task DeleteGlobalWodAsync(Uri server, string accessToken, Guid contestId, string reason, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, $"v1/platform/global/wods/{contestId}/delete", accessToken, JsonContent.Create(new PlatformActionRequest(reason), ContractsJsonContext.Default.PlatformActionRequest), cancellationToken);

    public Task<CloudChallenge> SaveGlobalChallengeAsync(Uri server, string accessToken, Guid? challengeId, ChallengeDraft draft, string reason, CancellationToken cancellationToken)
        => SendAsync(
            server, challengeId is null ? HttpMethod.Post : HttpMethod.Put, challengeId is null ? "v1/platform/global/challenges" : $"v1/platform/global/challenges/{challengeId}", accessToken,
            new GlobalChallengeRequest(ToRequest(draft), reason), ContractsJsonContext.Default.GlobalChallengeRequest, ContractsJsonContext.Default.ChallengeResponse, ToChallenge, cancellationToken);

    public Task DeleteGlobalChallengeAsync(Uri server, string accessToken, Guid challengeId, string reason, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, $"v1/platform/global/challenges/{challengeId}/delete", accessToken, JsonContent.Create(new PlatformActionRequest(reason), ContractsJsonContext.Default.PlatformActionRequest), cancellationToken);
}
