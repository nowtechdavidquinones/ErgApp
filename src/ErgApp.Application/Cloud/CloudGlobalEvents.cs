namespace ErgApp.Application.Cloud;

/// <summary>The WODs and challenges for every box, open or recent, with whether the athlete signed up for each.</summary>
public sealed record CloudGlobalEvents(IReadOnlyList<CloudContest> Wods, IReadOnlyList<CloudChallenge> Challenges);

/// <summary>The platform's WODs and challenges on the server: athletes list them and sign up; platform admins set them up.</summary>
public interface ICloudGlobalEvents
{
    Task<CloudGlobalEvents> GlobalEventsAsync(Uri server, string accessToken, CancellationToken cancellationToken);

    Task<CloudContest> JoinGlobalWodAsync(Uri server, string accessToken, Guid contestId, CancellationToken cancellationToken);

    Task JoinGlobalChallengeAsync(Uri server, string accessToken, Guid challengeId, bool join, CancellationToken cancellationToken);

    Task<CloudContest> SaveGlobalWodAsync(Uri server, string accessToken, Guid? contestId, ContestDraft draft, string reason, CancellationToken cancellationToken);

    Task DeleteGlobalWodAsync(Uri server, string accessToken, Guid contestId, string reason, CancellationToken cancellationToken);

    Task<CloudChallenge> SaveGlobalChallengeAsync(Uri server, string accessToken, Guid? challengeId, ChallengeDraft draft, string reason, CancellationToken cancellationToken);

    Task DeleteGlobalChallengeAsync(Uri server, string accessToken, Guid challengeId, string reason, CancellationToken cancellationToken);
}

/// <summary>
/// The platform's WODs and challenges for the athlete: signing up is their choice, since their name then reaches people
/// of other boxes. A platform admin sets them up from here too; the server decides who may.
/// </summary>
public sealed class GlobalEvents(CloudConnection cloud, ICloudGlobalEvents api)
{
    public async Task<bool> IsPlatformAdminAsync(CancellationToken cancellationToken)
        => (await cloud.ReadySessionAsync(cancellationToken))?.Account?.IsPlatformAdmin == true;

    public Task<CloudReply<T>> RunAsync<T>(Func<ICloudGlobalEvents, Uri, string, CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        return CloudReplies.RunAsync(cloud, (server, token, call) => action(api, server, token, call), cancellationToken);
    }

    public Task<CloudReply<bool>> RunAsync(Func<ICloudGlobalEvents, Uri, string, CancellationToken, Task> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        return CloudReplies.RunAsync(cloud, (server, token, call) => action(api, server, token, call), cancellationToken);
    }
}
