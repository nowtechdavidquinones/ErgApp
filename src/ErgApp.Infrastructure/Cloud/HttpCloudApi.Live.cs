using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Live;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>The box's live session, as an athlete takes part in it.</summary>
public sealed partial class HttpCloudApi : ICloudLive
{
    public async Task<IReadOnlyList<CloudLiveSession>> SessionsAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => await SendAsync<object, IReadOnlyList<LiveSummaryResponse>, IReadOnlyList<CloudLiveSession>>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/live", accessToken, null, null, ContractsJsonContext.Default.IReadOnlyListLiveSummaryResponse,
            sessions => [.. sessions.Select(live => new CloudLiveSession(live.Id, live.WodId, live.WodTitle, ToMode(live.Mode), ToPhase(live.Phase), live.Participants, live.Joined, live.OpenedAt))],
            cancellationToken);

    public Task<CloudLiveState> JoinAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken)
        => SendAsync<object, LiveMeResponse, CloudLiveState>(
            server, HttpMethod.Post, $"v1/live/{sessionId}/join", accessToken, null, null, ContractsJsonContext.Default.LiveMeResponse, ToState, cancellationToken);

    public Task LeaveAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, $"v1/live/{sessionId}/leave", accessToken, null, cancellationToken);

    public Task<CloudLiveState> ReadyAsync(Uri server, string accessToken, Guid sessionId, bool ready, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, $"v1/live/{sessionId}/ready", accessToken, new LiveReadyRequest(ready),
            ContractsJsonContext.Default.LiveReadyRequest, ContractsJsonContext.Default.LiveMeResponse, ToState, cancellationToken);

    public Task<CloudLiveState> SendAsync(Uri server, string accessToken, Guid sessionId, CloudLiveSample sample, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return SendAsync(
            server, HttpMethod.Post, $"v1/live/{sessionId}/samples", accessToken,
            new LiveSampleRequest(
                sample.Started, sample.Finished, sample.Machine, sample.SegmentIndex, sample.SegmentCount, sample.Station, sample.ElapsedMs,
                sample.Meters, sample.Calories, sample.PaceMs, sample.Watts, sample.StrokeRate, sample.HeartRate, sample.HeartZone, sample.Progress, sample.OverRateCap, sample.SegmentShare),
            ContractsJsonContext.Default.LiveSampleRequest, ContractsJsonContext.Default.LiveMeResponse, ToState, cancellationToken);
    }

    public Task<CloudLiveState> StateAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken)
        => SendAsync<object, LiveMeResponse, CloudLiveState>(
            server, HttpMethod.Get, $"v1/live/{sessionId}/me", accessToken, null, null, ContractsJsonContext.Default.LiveMeResponse, ToState, cancellationToken);

    private static CloudLiveState ToState(LiveMeResponse me) => new(
        me.SessionId, me.WodId, ToMode(me.Mode), ToPhase(me.Phase), me.ServerNow, me.StartsAt, me.Heat, me.CurrentHeat, me.MyTurn, me.Ready, me.FalseStart);

    internal static CloudLiveMode ToMode(string mode) => mode switch
    {
        LiveModes.Together => CloudLiveMode.Together,
        LiveModes.Heats => CloudLiveMode.Heats,
        _ => CloudLiveMode.Free,
    };

    internal static CloudLivePhase ToPhase(string phase) => phase switch
    {
        LivePhases.Preparing => CloudLivePhase.Preparing,
        LivePhases.Countdown => CloudLivePhase.Countdown,
        LivePhases.Racing => CloudLivePhase.Racing,
        LivePhases.HeatDone => CloudLivePhase.HeatDone,
        LivePhases.Closed => CloudLivePhase.Closed,
        _ => CloudLivePhase.Waiting,
    };
}
