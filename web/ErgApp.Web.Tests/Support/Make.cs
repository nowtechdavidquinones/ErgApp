using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Live;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;

namespace ErgApp.Web.Tests.Support;

/// <summary>Answers as the server writes them, with only what each test cares about filled in.</summary>
internal static class Make
{
    public static readonly DateTimeOffset Now = new(2026, 12, 4, 18, 0, 0, TimeSpan.Zero);

    public static WodResponse Wod(string title = "Remo y burpees", DateOnly? day = null, string kind = WodKinds.Daily, params WodSegmentDto[] segments)
        => new(Guid.NewGuid(), Panel.BoxId, day ?? DateOnly.FromDateTime(DateTime.Today), title, null, ResultScorings.ForTime, true, null,
            segments.Length == 0 ? [new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500)] : segments,
            Now.AddHours(-12), Now.AddHours(6), kind, WodAttemptRules.Best);

    public static LiveSnapshotResponse Live(
        Guid id,
        string mode = LiveModes.Free,
        string phase = LivePhases.Waiting,
        IReadOnlyList<LiveAthleteResponse>? athletes = null,
        IReadOnlyList<LiveHeatEntryResponse>? inside = null,
        IReadOnlyList<LiveHeatResponse>? heats = null,
        int currentHeat = 1,
        int heatCount = 1,
        string title = "Remo y burpees")
        => new(id, mode, phase, LiveViews.Day, new LiveWodResponse(Guid.NewGuid(), title, ResultScorings.ForTime, 1, Now.AddHours(3), [ResultMachines.Row], []),
            Now, null, currentHeat, heatCount, mode == LiveModes.Heats ? 6 : 0, (inside?.Count ?? athletes?.Count) ?? 0,
            athletes ?? [], heats ?? [], null, [], false, [], inside);

    public static LiveAthleteResponse Athlete(Guid userId, string name, int heat = 1, bool ready = false, bool started = false, int meters = 0)
        => new(userId, name, null, null, heat, 1, 0, ready, true, started, false, false, false, ResultMachines.Row, 0, 1, null, 0, meters, 0, null, null, null, null, null, 0, null, null);

    public static LiveHeatEntryResponse Entry(Guid userId, string name, int lane = 0, bool ready = false)
        => new(userId, name, lane, ready, null, null);

    public static LiveSummaryResponse Summary(Guid id, string phase = LivePhases.Waiting, string title = "Remo y burpees")
        => new(id, Guid.NewGuid(), title, LiveModes.Free, phase, 0, false, Now);

    public static MemberResponse Member(Guid userId, string name, bool suspended = false, bool pending = false)
        => new(userId, name, null, false, false, suspended, Now.AddDays(-30), pending);
}
