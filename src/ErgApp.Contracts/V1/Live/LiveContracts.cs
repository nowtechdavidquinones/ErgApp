using ErgApp.Contracts.V1.Wods;

namespace ErgApp.Contracts.V1.Live;

/// <summary>How the athletes of a live session start.</summary>
public static class LiveModes
{
    /// <summary>Each one when they arrive.</summary>
    public const string Free = "free";

    /// <summary>Everybody at once, after the coach's countdown.</summary>
    public const string Together = "together";

    /// <summary>Several «together» starts in a row (a competition of a day).</summary>
    public const string Heats = "heats";
}

public static class LivePhases
{
    public const string Waiting = "waiting";
    public const string Preparing = "preparing";
    public const string Countdown = "countdown";
    public const string Racing = "racing";
    public const string HeatDone = "heat_done";
    public const string Closed = "closed";
}

/// <summary>What the box's screen shows.</summary>
public static class LiveViews
{
    public const string Day = "day";
    public const string Cards = "cards";
    public const string Race = "race";
    public const string Between = "between";
    public const string Podium = "podium";
}

/// <summary>How the starts are shared out automatically.</summary>
public static class LiveHeatOrders
{
    public const string Order = "order";
    public const string Category = "category";
}

/// <summary>Opens a live session with a WOD of the box that is open now. <see cref="Lanes"/> only counts by heats (1 to 12).</summary>
public sealed record OpenLiveRequest(Guid WodId, string? Mode, int? Lanes = null);

/// <summary>«Quick»: a new extra WOD, open for a few hours from now, and its live session.</summary>
public sealed record QuickLiveRequest(WodRequest? Wod, string? Mode, int? Lanes = null);

public sealed record LiveSummaryResponse(Guid Id, Guid WodId, string WodTitle, string Mode, string Phase, int Participants, bool Joined, DateTimeOffset OpenedAt);

/// <summary>
/// What an athlete's phone sends every second while they train: never stored. <see cref="Machine"/> is null at a
/// station off the machines, where <see cref="Station"/> says what («Burpees · 10 reps»). <see cref="PaceMs"/> is per
/// 500 m (1000 m on the bike). <see cref="Progress"/> is the part of the plan done, from 0 to 1.
/// </summary>
public sealed record LiveSampleRequest(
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

public sealed record LiveReadyRequest(bool Ready);

/// <summary>
/// Where the athlete stands: the phase of the session, their start and whether it is their turn. During the countdown
/// the phone counts down to <see cref="StartsAt"/> with <see cref="ServerNow"/> to correct its own clock.
/// </summary>
public sealed record LiveMeResponse(
    Guid SessionId,
    Guid WodId,
    string Mode,
    string Phase,
    DateTimeOffset ServerNow,
    DateTimeOffset? StartsAt,
    int Heat,
    int CurrentHeat,
    bool MyTurn,
    bool Ready,
    bool FalseStart);

public sealed record LiveParticipantRequest(Guid UserId);

/// <summary>Moves athletes between the starts still to come, in lane order.</summary>
public sealed record LiveHeatsRequest(IReadOnlyList<LiveHeatAssignment>? Assignments);

public sealed record LiveHeatAssignment(Guid UserId, int Heat);

/// <summary>Shares out the starts to come: <see cref="LiveHeatOrders"/>.</summary>
public sealed record LiveAutoHeatsRequest(string? By);

/// <summary>The code a box screen shows, as the coach types it.</summary>
public sealed record PairScreenRequest(string? Code);

public sealed record ScreenResponse(Guid Id, DateTimeOffset PairedAt);

/// <summary>A new box screen: the code to show and its token, given only now.</summary>
public sealed record ScreenPairingResponse(string Code, string Token, DateTimeOffset ExpiresAt);

/// <summary>A box screen's answer: its code while it waits for a coach, its live session once paired.</summary>
public sealed record ScreenStateResponse(bool Paired, string? Code, DateTimeOffset? CodeExpiresAt, LiveSnapshotResponse? Live);

/// <summary>
/// What the box's screen shows of a live session at this moment. The user ids, and the screens paired with it, are
/// only for the app: a screen gets names and numbers. <see cref="Inside"/> (newer servers, for the coach only) is
/// everyone in the session, training yet or not; older servers leave it out.
/// </summary>
public sealed record LiveSnapshotResponse(
    Guid Id,
    string Mode,
    string Phase,
    string View,
    LiveWodResponse Wod,
    DateTimeOffset ServerNow,
    DateTimeOffset? StartsAt,
    int CurrentHeat,
    int HeatCount,
    int Lanes,
    int Participants,
    IReadOnlyList<LiveAthleteResponse> Athletes,
    IReadOnlyList<LiveHeatResponse> Heats,
    LiveHeatResultResponse? LastHeat,
    IReadOnlyList<LiveRankingRowResponse> Ranking,
    bool RankingHidden,
    IReadOnlyList<ScreenResponse> Screens,
    IReadOnlyList<LiveHeatEntryResponse>? Inside = null);

/// <summary>The session's WOD: <see cref="Scoring"/> as in <see cref="ErgApp.Contracts.V1.Results.ResultScorings"/>, its machines as in results.</summary>
public sealed record LiveWodResponse(Guid Id, string Title, string Scoring, int Segments, DateTimeOffset ClosesAt, IReadOnlyList<string> Machines, IReadOnlyList<LivePieceResponse> Pieces);

/// <summary>
/// A piece of the WOD for the course on the screen: its machine (as in results) or its movement code, its target
/// (<see cref="ErgApp.Contracts.V1.Results.ResultTargets"/>) and how long it usually takes, for its share of the lane.
/// </summary>
public sealed record LivePieceResponse(string? Machine, string? Movement, string Activity, string Target, int TargetValue, int EstimateMs);

public sealed record LiveAthleteResponse(
    Guid? UserId,
    string Name,
    string? Sex,
    string? AgeGroup,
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
    int? GapMeters,
    int? GapMs,
    double? SegmentShare = null);

public sealed record LiveHeatResponse(int Number, bool Done, IReadOnlyList<LiveHeatEntryResponse> Athletes);

public sealed record LiveHeatEntryResponse(Guid? UserId, string Name, int Lane, bool Ready, string? Sex, string? AgeGroup);

public sealed record LiveHeatResultResponse(int Number, IReadOnlyList<LiveHeatPlaceResponse> Places);

/// <summary>A place in a start, from the live numbers: position 0 for whoever did not finish.</summary>
public sealed record LiveHeatPlaceResponse(int Position, Guid? UserId, string Name, bool Finished, bool FalseStart, int ElapsedMs, int Meters, int Calories);

/// <summary>A row of the WOD's provisional ranking: the screen name, the division and the group, and the score.</summary>
public sealed record LiveRankingRowResponse(
    int Position,
    Guid? UserId,
    string Name,
    bool Scaled,
    string? Sex,
    string? AgeGroup,
    bool IsFinished,
    int TotalTimeMs,
    int CompletedSegments,
    int PartialWork,
    int TotalMeters,
    int TotalCalories);
