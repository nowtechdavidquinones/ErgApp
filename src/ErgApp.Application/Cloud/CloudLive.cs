namespace ErgApp.Application.Cloud;

/// <summary>How the athletes of the box's live session start.</summary>
public enum CloudLiveMode
{
    /// <summary>Each one when they arrive.</summary>
    Free,

    /// <summary>Everybody at once, after the coach's countdown.</summary>
    Together,

    /// <summary>Several «together» starts in a row.</summary>
    Heats,
}

public enum CloudLivePhase
{
    Waiting,

    /// <summary>The phones of the start program their monitor and say they are ready.</summary>
    Preparing,

    /// <summary>Ten seconds on the server's clock; rowing now is a false start.</summary>
    Countdown,

    Racing,

    HeatDone,

    Closed,
}

/// <summary>A live session open in the athlete's box, with the WOD it goes with.</summary>
public sealed record CloudLiveSession(Guid Id, Guid WodId, string WodTitle, CloudLiveMode Mode, CloudLivePhase Phase, int Participants, bool Joined, DateTimeOffset OpenedAt)
{
    public bool IsOpen => Phase != CloudLivePhase.Closed;
}

/// <summary>
/// Where the athlete stands in a live session: the phase, their start and whether it is their turn. During the
/// countdown the phone counts down to <see cref="StartsAt"/>, corrected by <see cref="ServerNow"/>.
/// </summary>
public sealed record CloudLiveState(
    Guid SessionId,
    Guid WodId,
    CloudLiveMode Mode,
    CloudLivePhase Phase,
    DateTimeOffset ServerNow,
    DateTimeOffset? StartsAt,
    int Heat,
    int CurrentHeat,
    bool MyTurn,
    bool Ready,
    bool FalseStart)
{
    /// <summary>The coach gives the start: everybody together or by heats.</summary>
    public bool HasCoachStart => Mode != CloudLiveMode.Free;
}

/// <summary>
/// The athlete's numbers of this second, as the screen shows them; never stored. <see cref="Machine"/> is <c>row</c>,
/// <c>ski</c> or <c>bike</c>, or null at a station off the machines, which <see cref="Station"/> names.
/// </summary>
public sealed record CloudLiveSample(
    bool Started,
    bool Finished,
    string? Machine,
    int SegmentIndex,
    int SegmentCount,
    string? Station,
    int ElapsedMs,
    int Meters,
    int Calories,
    int? PaceMs,
    int? Watts,
    int? StrokeRate,
    int? HeartRate,
    int? HeartZone,
    double Progress,
    bool OverRateCap,
    double? SegmentShare = null);

/// <summary>The live sessions on the server, as an athlete takes part in them.</summary>
public interface ICloudLive
{
    Task<IReadOnlyList<CloudLiveSession>> SessionsAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task<CloudLiveState> JoinAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken);

    Task LeaveAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken);

    Task<CloudLiveState> ReadyAsync(Uri server, string accessToken, Guid sessionId, bool ready, CancellationToken cancellationToken);

    Task<CloudLiveState> SendAsync(Uri server, string accessToken, Guid sessionId, CloudLiveSample sample, CancellationToken cancellationToken);

    Task<CloudLiveState> StateAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken);
}

/// <summary>Why a live call did not work, in the athlete's terms.</summary>
public enum CloudLiveProblem
{
    None,

    /// <summary>No network: the workout goes on and its result uploads later.</summary>
    Unreachable,

    /// <summary>The coach closed it, or it is gone (the WOD closed, the server restarted).</summary>
    Gone,

    /// <summary>The athlete is no longer in it (they left, or a coach took them out).</summary>
    NotJoined,

    /// <summary>It has as many people as it can take.</summary>
    Full,

    Other,
}

/// <summary>An answer from a live call: the athlete's state, or why there is none.</summary>
public sealed record CloudLiveReply(CloudLiveState? State, CloudLiveProblem Problem)
{
    public static CloudLiveReply Of(CloudLiveState state) => new(state, CloudLiveProblem.None);
}

/// <summary>
/// The box's live session for the athlete: what is open in their box, joining it from Home, being ready and sending
/// their numbers. Nothing here is needed to train: without network the workout goes on and its result uploads later.
/// </summary>
public sealed class BoxLive(CloudConnection cloud, ICloudLive api)
{
    /// <summary>The live sessions open now in the athlete's active box; none without network or box.</summary>
    public async Task<IReadOnlyList<CloudLiveSession>> OpenAsync(CancellationToken cancellationToken)
    {
        CloudSession? session = await cloud.ReadySessionAsync(cancellationToken);
        if (session?.ActiveBox is not CloudBox box)
        {
            return [];
        }

        try
        {
            IReadOnlyList<CloudLiveSession> sessions = await cloud.CallAsync((server, token, call) => api.SessionsAsync(server, token, box.BoxId, call), cancellationToken);
            return [.. sessions.Where(live => live.IsOpen)];
        }
        catch (Exception exception) when (exception is CloudApiException or CloudSignedOutException)
        {
            return [];
        }
    }

    public Task<CloudLiveReply> JoinAsync(Guid sessionId, CancellationToken cancellationToken)
        => ReplyAsync((server, token, call) => api.JoinAsync(server, token, sessionId, call), cancellationToken);

    public Task<CloudLiveReply> ReadyAsync(Guid sessionId, bool ready, CancellationToken cancellationToken)
        => ReplyAsync((server, token, call) => api.ReadyAsync(server, token, sessionId, ready, call), cancellationToken);

    public Task<CloudLiveReply> SendAsync(Guid sessionId, CloudLiveSample sample, CancellationToken cancellationToken)
        => ReplyAsync((server, token, call) => api.SendAsync(server, token, sessionId, sample, call), cancellationToken);

    public Task<CloudLiveReply> StateAsync(Guid sessionId, CancellationToken cancellationToken)
        => ReplyAsync((server, token, call) => api.StateAsync(server, token, sessionId, call), cancellationToken);

    /// <summary>Leaves the session; without network it does not matter, the coach can take them out.</summary>
    public async Task LeaveAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        try
        {
            await cloud.CallAsync(async (server, token, call) =>
            {
                await api.LeaveAsync(server, token, sessionId, call);
                return true;
            }, cancellationToken);
        }
        catch (Exception exception) when (exception is CloudApiException or CloudSignedOutException)
        {
        }
    }

    internal static CloudLiveProblem ProblemOf(CloudApiException exception) => exception.Failure switch
    {
        CloudFailure.Unreachable => CloudLiveProblem.Unreachable,
        _ => exception.Code switch
        {
            "not_found" or "live_closed" => CloudLiveProblem.Gone,
            "live_not_joined" => CloudLiveProblem.NotJoined,
            "live_full" => CloudLiveProblem.Full,
            _ => CloudLiveProblem.Other,
        },
    };

    private async Task<CloudLiveReply> ReplyAsync(Func<Uri, string, CancellationToken, Task<CloudLiveState>> call, CancellationToken cancellationToken)
    {
        try
        {
            return CloudLiveReply.Of(await cloud.CallAsync(call, cancellationToken));
        }
        catch (CloudApiException exception)
        {
            return new CloudLiveReply(null, ProblemOf(exception));
        }
        catch (CloudSignedOutException)
        {
            return new CloudLiveReply(null, CloudLiveProblem.Gone);
        }
    }
}
