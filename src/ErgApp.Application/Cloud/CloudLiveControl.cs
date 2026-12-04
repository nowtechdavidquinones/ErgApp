namespace ErgApp.Application.Cloud;

/// <summary>A live session as its coach runs it: the athletes of the start, every start, the last places and the screens.</summary>
public sealed record CloudLiveSnapshot(
    Guid Id,
    Guid WodId,
    string WodTitle,
    CloudLiveMode Mode,
    CloudLivePhase Phase,
    DateTimeOffset ServerNow,
    DateTimeOffset? StartsAt,
    int CurrentHeat,
    int HeatCount,
    int Lanes,
    int Participants,
    IReadOnlyList<CloudLiveAthlete> Athletes,
    IReadOnlyList<CloudLiveHeat> Heats,
    CloudLiveHeatResult? LastHeat,
    IReadOnlyList<CloudLiveScreen> Screens,
    bool RankingHidden)
{
    public bool IsClosed => Phase == CloudLivePhase.Closed;

    /// <summary>Everyone in the session, training yet or not (newer servers; empty from older ones).</summary>
    public IReadOnlyList<CloudLiveEntry> Inside { get; init; } = [];
}

/// <summary>An athlete of the start (or training now, in a free session) with their live numbers.</summary>
public sealed record CloudLiveAthlete(
    Guid UserId,
    string Name,
    int Heat,
    int Lane,
    int Position,
    bool Ready,
    bool Signal,
    bool Started,
    bool Finished,
    bool FalseStart,
    bool OverRateCap,
    string? Machine,
    string? Station,
    int ElapsedMs,
    int Meters,
    int Calories,
    int? PaceMs,
    int? HeartRate,
    double Progress);

public sealed record CloudLiveHeat(int Number, bool Done, IReadOnlyList<CloudLiveEntry> Athletes);

public sealed record CloudLiveEntry(Guid UserId, string Name, int Lane, bool Ready, string? Sex, string? AgeGroup);

public sealed record CloudLiveHeatResult(int Number, IReadOnlyList<CloudLivePlace> Places);

/// <summary>A place in a start from the live numbers; position 0 for whoever did not finish.</summary>
public sealed record CloudLivePlace(int Position, string Name, bool Finished, bool FalseStart, int ElapsedMs, int Meters);

/// <summary>A box screen paired with the session; it can only watch it.</summary>
public sealed record CloudLiveScreen(Guid Id, DateTimeOffset PairedAt);

/// <summary>Running the box's live sessions: open, prepare and start each start, share out the starts, pair screens, close.</summary>
public interface ICloudLiveControl
{
    Task<IReadOnlyList<CloudLiveSession>> LiveSessionsAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken);

    Task<CloudLiveSnapshot> OpenLiveAsync(Uri server, string accessToken, Guid boxId, Guid wodId, CloudLiveMode mode, int lanes, CancellationToken cancellationToken);

    /// <summary>«Quick»: a new extra WOD open for a few hours from now with this plan, and its live session.</summary>
    Task<CloudLiveSnapshot> QuickLiveAsync(Uri server, string accessToken, Guid boxId, WodDraft draft, CloudLiveMode mode, int lanes, CancellationToken cancellationToken);

    Task<CloudLiveSnapshot> LiveAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, CancellationToken cancellationToken);

    /// <summary>One of the session's steps: <see cref="LiveSteps"/>.</summary>
    Task<CloudLiveSnapshot> LiveStepAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, string stepName, CancellationToken cancellationToken);

    Task<CloudLiveSnapshot> AssignHeatsAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, IReadOnlyList<(Guid UserId, int Heat)> assignments, CancellationToken cancellationToken);

    Task<CloudLiveSnapshot> AutoHeatsAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, bool byCategory, CancellationToken cancellationToken);

    Task<CloudLiveSnapshot> AddLiveAthleteAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, Guid userId, CancellationToken cancellationToken);

    Task<CloudLiveSnapshot> RemoveLiveAthleteAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, Guid userId, CancellationToken cancellationToken);

    Task<CloudLiveScreen> PairScreenAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, string code, CancellationToken cancellationToken);

    Task DisconnectScreenAsync(Uri server, string accessToken, Guid boxId, Guid sessionId, Guid screenId, CancellationToken cancellationToken);
}

/// <summary>The steps a coach takes with a live session, in the server's words.</summary>
public static class LiveSteps
{
    public const string Prepare = "prepare";
    public const string Start = "start";
    public const string Finish = "finish";
    public const string Next = "next";
    public const string Close = "close";
}

/// <summary>
/// The box's live sessions as its coaches and managers run them from the app. The server decides who may; each step
/// goes straight to it, so running a live session needs network (the athletes keep training without it).
/// </summary>
public sealed class BoxLiveControl(CloudConnection cloud, ICloudLiveControl api)
{
    public Task<CloudReply<T>> RunAsync<T>(Func<ICloudLiveControl, Uri, string, CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        return CloudReplies.RunAsync(cloud, (server, token, call) => action(api, server, token, call), cancellationToken);
    }

    public Task<CloudReply<bool>> RunAsync(Func<ICloudLiveControl, Uri, string, CancellationToken, Task> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        return CloudReplies.RunAsync(cloud, (server, token, call) => action(api, server, token, call), cancellationToken);
    }
}
