using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Live;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>The box's live sessions, as its coaches run them.</summary>
public sealed partial class HttpCloudApi : ICloudLiveControl
{
    public Task<IReadOnlyList<CloudLiveSession>> LiveSessionsAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        => SessionsAsync(server, accessToken, boxId, cancellationToken);

    public Task<CloudLiveSnapshot> OpenLiveAsync(Uri server, string accessToken, Guid boxId, Guid wodId, CloudLiveMode mode, int lanes, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, $"v1/boxes/{boxId}/live", accessToken, new OpenLiveRequest(wodId, FromMode(mode), lanes),
            ContractsJsonContext.Default.OpenLiveRequest, ContractsJsonContext.Default.LiveSnapshotResponse, ToSnapshot, cancellationToken);

    public Task<CloudLiveSnapshot> QuickLiveAsync(Uri server, string accessToken, Guid boxId, WodDraft draft, CloudLiveMode mode, int lanes, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, $"v1/boxes/{boxId}/live/quick", accessToken, new QuickLiveRequest(WodPlanMapping.ToRequest(draft), FromMode(mode), lanes),
            ContractsJsonContext.Default.QuickLiveRequest, ContractsJsonContext.Default.LiveSnapshotResponse, ToSnapshot, cancellationToken);

    public Task<CloudLiveSnapshot> LiveAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, CancellationToken cancellationToken)
        => SendAsync<object, LiveSnapshotResponse, CloudLiveSnapshot>(
            server, HttpMethod.Get, $"v1/boxes/{boxId}/live/{sessionId}", accessToken, null, null, ContractsJsonContext.Default.LiveSnapshotResponse, ToSnapshot, cancellationToken);

    public Task<CloudLiveSnapshot> LiveStepAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, string stepName, CancellationToken cancellationToken)
    {
        if (stepName is not (LiveSteps.Prepare or LiveSteps.Start or LiveSteps.Finish or LiveSteps.Next or LiveSteps.Close))
        {
            throw new ArgumentException("That is not a step of a live session.", nameof(stepName));
        }

        return SendAsync<object, LiveSnapshotResponse, CloudLiveSnapshot>(
            server, HttpMethod.Post, $"v1/boxes/{boxId}/live/{sessionId}/{stepName}", accessToken, null, null, ContractsJsonContext.Default.LiveSnapshotResponse, ToSnapshot, cancellationToken);
    }

    public Task<CloudLiveSnapshot> AssignHeatsAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, IReadOnlyList<(Guid UserId, int Heat)> assignments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assignments);
        return SendAsync(
            server, HttpMethod.Put, $"v1/boxes/{boxId}/live/{sessionId}/heats", accessToken,
            new LiveHeatsRequest([.. assignments.Select(assignment => new LiveHeatAssignment(assignment.UserId, assignment.Heat))]),
            ContractsJsonContext.Default.LiveHeatsRequest, ContractsJsonContext.Default.LiveSnapshotResponse, ToSnapshot, cancellationToken);
    }

    public Task<CloudLiveSnapshot> AutoHeatsAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, bool byCategory, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, $"v1/boxes/{boxId}/live/{sessionId}/heats/auto", accessToken,
            new LiveAutoHeatsRequest(byCategory ? LiveHeatOrders.Category : LiveHeatOrders.Order),
            ContractsJsonContext.Default.LiveAutoHeatsRequest, ContractsJsonContext.Default.LiveSnapshotResponse, ToSnapshot, cancellationToken);

    public Task<CloudLiveSnapshot> AddLiveAthleteAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, Guid userId, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, $"v1/boxes/{boxId}/live/{sessionId}/participants", accessToken, new LiveParticipantRequest(userId),
            ContractsJsonContext.Default.LiveParticipantRequest, ContractsJsonContext.Default.LiveSnapshotResponse, ToSnapshot, cancellationToken);

    public Task<CloudLiveSnapshot> RemoveLiveAthleteAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, Guid userId, CancellationToken cancellationToken)
        => SendAsync<object, LiveSnapshotResponse, CloudLiveSnapshot>(
            server, HttpMethod.Delete, $"v1/boxes/{boxId}/live/{sessionId}/participants/{userId}", accessToken, null, null, ContractsJsonContext.Default.LiveSnapshotResponse, ToSnapshot, cancellationToken);

    public Task<CloudLiveScreen> PairScreenAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, string code, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, $"v1/boxes/{boxId}/live/{sessionId}/screens", accessToken, new PairScreenRequest(code),
            ContractsJsonContext.Default.PairScreenRequest, ContractsJsonContext.Default.ScreenResponse, screen => new CloudLiveScreen(screen.Id, screen.PairedAt), cancellationToken);

    public Task DisconnectScreenAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, Guid screenId, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Delete, $"v1/boxes/{boxId}/live/{sessionId}/screens/{screenId}", accessToken, null, cancellationToken);

    private static string FromMode(CloudLiveMode mode) => mode switch
    {
        CloudLiveMode.Together => LiveModes.Together,
        CloudLiveMode.Heats => LiveModes.Heats,
        _ => LiveModes.Free,
    };

    private static CloudLiveSnapshot ToSnapshot(LiveSnapshotResponse live) => new(
        live.Id,
        live.Wod.Id,
        live.Wod.Title,
        ToMode(live.Mode),
        ToPhase(live.Phase),
        live.ServerNow,
        live.StartsAt,
        live.CurrentHeat,
        live.HeatCount,
        live.Lanes,
        live.Participants,
        [.. live.Athletes.Select(athlete => new CloudLiveAthlete(
            athlete.UserId ?? Guid.Empty,
            athlete.Name,
            athlete.Heat,
            athlete.Lane,
            athlete.Position,
            athlete.Ready,
            athlete.Signal,
            athlete.Started,
            athlete.Finished,
            athlete.FalseStart,
            athlete.OverRateCap,
            athlete.Machine,
            athlete.Station,
            athlete.ElapsedMs,
            athlete.Meters,
            athlete.Calories,
            athlete.PaceMs,
            athlete.HeartRate,
            athlete.Progress))],
        [.. live.Heats.Select(heat => new CloudLiveHeat(
            heat.Number,
            heat.Done,
            [.. heat.Athletes.Select(entry => new CloudLiveEntry(entry.UserId ?? Guid.Empty, entry.Name, entry.Lane, entry.Ready, entry.Sex, entry.AgeGroup))]))],
        live.LastHeat is null ? null : new CloudLiveHeatResult(
            live.LastHeat.Number,
            [.. live.LastHeat.Places.Select(place => new CloudLivePlace(place.Position, place.Name, place.Finished, place.FalseStart, place.ElapsedMs, place.Meters))]),
        [.. live.Screens.Select(screen => new CloudLiveScreen(screen.Id, screen.PairedAt))],
        live.RankingHidden)
    {
        Inside = [.. (live.Inside ?? []).Select(entry => new CloudLiveEntry(entry.UserId ?? Guid.Empty, entry.Name, entry.Lane, entry.Ready, entry.Sex, entry.AgeGroup))],
    };
}
