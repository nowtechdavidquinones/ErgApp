namespace ErgApp.Contracts.V1.Stats;

/// <summary>
/// The box's numbers for its coaches: the last 12 weeks (oldest first, Mondays in the box's days), its active members
/// and how many trained in the last 30 days, this month's metres per athlete (top 10) and the athletes in each WOD of
/// the last four weeks (newest first).
/// </summary>
public sealed record BoxStatsResponse(
    IReadOnlyList<BoxWeekResponse> Weeks,
    int Members,
    int ActiveLast30Days,
    IReadOnlyList<BoxAthleteTotalResponse> TopThisMonth,
    IReadOnlyList<BoxWodTurnoutResponse> Wods);

public sealed record BoxWeekResponse(DateOnly Monday, int Workouts, int Athletes, long Meters);

public sealed record BoxAthleteTotalResponse(Guid UserId, string DisplayName, long Meters, int Workouts);

public sealed record BoxWodTurnoutResponse(Guid WodId, string Title, DateOnly Day, int Athletes);
