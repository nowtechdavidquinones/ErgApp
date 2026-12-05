using ErgApp.Contracts.V1.Wods;

namespace ErgApp.Contracts.V1.Plans;

/// <summary>
/// A box's training plan as its coach writes it: a name (80), notes (1000), how many weeks (1 to 12) and the sessions
/// (up to two a day). A session is written as a WOD's workout is: its title, notes, scoring and segments.
/// </summary>
public sealed record PlanRequest(string Name, string? Description, int Weeks, IReadOnlyList<PlanSessionDto> Sessions);

/// <summary>A session: its week (1 on), its day (1 Monday … 7 Sunday) and the workout.</summary>
public sealed record PlanSessionDto(
    int Week,
    int Day,
    string Title,
    string? Notes,
    string Scoring,
    bool TransitionsIncluded,
    int? TimeCapMs,
    IReadOnlyList<WodSegmentDto> Segments);

/// <summary>A plan in the box's list; <see cref="MyStart"/> and <see cref="MyWeek"/> only if the caller follows it (no week before it starts or after it ends).</summary>
public sealed record PlanSummaryResponse(
    Guid Id,
    Guid BoxId,
    string Name,
    string? Description,
    int Weeks,
    int Sessions,
    int Athletes,
    DateOnly? MyStart,
    int? MyWeek,
    DateTimeOffset UpdatedAt);

/// <summary>A whole plan; <see cref="Roster"/> only for the box's coaches.</summary>
public sealed record PlanResponse(
    Guid Id,
    Guid BoxId,
    string Name,
    string? Description,
    int Weeks,
    IReadOnlyList<PlanSessionDto> Sessions,
    int Athletes,
    DateOnly? MyStart,
    int? MyWeek,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<PlanAthleteResponse>? Roster);

public sealed record PlanAthleteResponse(Guid UserId, string DisplayName, DateOnly StartMonday, int? Week);

/// <summary>Joins a plan (<c>PUT /v1/me/plans/{planId}</c>), or moves one's start: a Monday up to 12 weeks back or ahead of today in the box.</summary>
public sealed record PlanEnrollmentRequest(DateOnly StartMonday);

/// <summary>A plan the caller follows, today: the week they are in (none before it starts) and today's sessions (none on a day off).</summary>
public sealed record PlanTodayResponse(
    Guid PlanId,
    string PlanName,
    int Weeks,
    DateOnly StartMonday,
    DateOnly Day,
    int? Week,
    int DayOfWeek,
    IReadOnlyList<PlanSessionDto> Sessions);
