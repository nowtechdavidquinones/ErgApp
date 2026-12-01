namespace ErgApp.Application.Cloud;

/// <summary>The box's challenges that are on or coming, with the athlete's standing in those on.</summary>
public sealed record ChallengesToday(IReadOnlyList<(CloudChallenge Challenge, CloudChallengeStanding? Standing)> Challenges, CloudProblem Problem)
{
    public static readonly ChallengesToday None = new([], CloudProblem.NotSignedIn);
}

/// <summary>
/// The box's challenges for the athlete, and their profile for the rankings. They need the server: without network the
/// app says so, and every workout done meanwhile is counted once it is sent.
/// </summary>
public sealed class BoxChallenges(CloudConnection cloud, ICloudChallenges api, TimeProvider timeProvider)
{
    public async Task<ChallengesToday> LoadAsync(CancellationToken cancellationToken)
    {
        CloudSession? session = await cloud.ReadySessionAsync(cancellationToken);
        CloudBox? box = session?.Account?.Boxes.FirstOrDefault(candidate => !candidate.IsSuspended);
        if (box is null)
        {
            return session is null ? ChallengesToday.None : new ChallengesToday([], CloudProblem.None);
        }

        try
        {
            DateOnly today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
            IReadOnlyList<CloudChallenge> all = await cloud.CallAsync((server, token, call) => api.ListAsync(server, token, box.BoxId, call), cancellationToken);
            List<(CloudChallenge, CloudChallengeStanding?)> shown = [];
            foreach (CloudChallenge challenge in all.Where(challenge => challenge.LastDay >= today).OrderBy(challenge => challenge.FirstDay))
            {
                CloudChallengeStanding? standing = challenge.FirstDay <= today
                    ? await cloud.CallAsync((server, token, call) => api.StandingAsync(server, token, box.BoxId, challenge.Id, new CloudRankingFilter(), call), cancellationToken)
                    : null;
                shown.Add((challenge, standing));
            }

            return new ChallengesToday(shown, CloudProblem.None);
        }
        catch (CloudSignedOutException signedOut)
        {
            return ChallengesToday.None with { Problem = signedOut.Reason };
        }
        catch (CloudApiException exception)
        {
            return new ChallengesToday([], exception.Failure == CloudFailure.Unreachable ? CloudProblem.Unreachable : CloudProblem.Other);
        }
    }

    public async Task<(CloudChallengeStanding? Standing, CloudProblem Problem)> StandingAsync(CloudChallenge challenge, CloudRankingFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        try
        {
            return (await cloud.CallAsync((server, token, call) => api.StandingAsync(server, token, challenge.BoxId, challenge.Id, filter, call), cancellationToken), CloudProblem.None);
        }
        catch (CloudSignedOutException signedOut)
        {
            return (null, signedOut.Reason);
        }
        catch (CloudApiException exception)
        {
            return (null, exception.Failure == CloudFailure.Unreachable ? CloudProblem.Unreachable : CloudProblem.Other);
        }
    }

    public async Task<(CloudProfile? Profile, CloudProblem Problem)> ProfileAsync(CancellationToken cancellationToken)
    {
        try
        {
            return (await cloud.CallAsync(api.ProfileAsync, cancellationToken), CloudProblem.None);
        }
        catch (CloudSignedOutException signedOut)
        {
            return (null, signedOut.Reason);
        }
        catch (CloudApiException exception)
        {
            return (null, exception.Failure == CloudFailure.Unreachable ? CloudProblem.Unreachable : CloudProblem.Other);
        }
    }

    /// <summary>Saves the profile; a value the server does not accept comes back as <see cref="CloudProblem.Other"/>.</summary>
    public async Task<CloudProblem> SaveProfileAsync(CloudProfile profile, CancellationToken cancellationToken)
    {
        try
        {
            await cloud.CallAsync(
                async (server, token, call) =>
                {
                    await api.SaveProfileAsync(server, token, profile, call);
                    return true;
                },
                cancellationToken);
            return CloudProblem.None;
        }
        catch (CloudSignedOutException signedOut)
        {
            return signedOut.Reason;
        }
        catch (CloudApiException exception)
        {
            return exception.Failure == CloudFailure.Unreachable ? CloudProblem.Unreachable : CloudProblem.Other;
        }
    }
}
