using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Domain.Plans;

/// <summary>
/// A box's training plan of several weeks («Base aeróbica 6 semanas»): its coach writes the sessions of each week and
/// day; athletes who join pick the Monday they start, and every day the app shows them that day's session.
/// </summary>
public sealed class TrainingPlan
{
    public const int MaximumNameLength = 80;
    public const int MaximumDescriptionLength = 1000;
    public const int LongestInWeeks = 12;
    public const int MostSessionsPerDay = 2;

    private List<PlanSession> _sessions = [];

    private TrainingPlan()
    {
        Name = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid BoxId { get; private set; }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    public int Weeks { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Week by week, Monday first; a day has up to <see cref="MostSessionsPerDay"/>.</summary>
    public IReadOnlyList<PlanSession> Sessions => _sessions;

    public static IReadOnlyList<string> Problems(PlanInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        List<string> problems = [];
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > MaximumNameLength)
        {
            problems.Add("name");
        }

        if (input.Description?.Trim().Length > MaximumDescriptionLength)
        {
            problems.Add("description");
        }

        if (input.Weeks is < 1 or > LongestInWeeks)
        {
            problems.Add("weeks");
        }

        IReadOnlyList<PlanSession> sessions = input.Sessions ?? [];
        if (sessions.Any(session => session is null || session.Week < 1 || session.Week > input.Weeks || session.Day is < 1 or > 7)
            || sessions.Where(session => session is not null).GroupBy(session => (session.Week, session.Day)).Any(day => day.Count() > MostSessionsPerDay))
        {
            problems.Add("days");
        }

        if (sessions.Any(session => session?.Workout is null || Wod.Problems(session.Workout).Count > 0))
        {
            problems.Add("sessions");
        }

        return problems;
    }

    public static TrainingPlan Create(Guid boxId, PlanInput input, Guid coachId, DateTimeOffset now)
    {
        TrainingPlan plan = new()
        {
            Id = Guid.NewGuid(),
            BoxId = boxId,
            CreatedBy = coachId,
            CreatedAt = now,
        };
        plan.Change(input, now);
        return plan;
    }

    public void Change(PlanInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        Name = input.Name.Trim();
        Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        Weeks = input.Weeks;
        UpdatedAt = now;
        _sessions = [.. (input.Sessions ?? []).OrderBy(session => session.Week).ThenBy(session => session.Day)
            .Select(session => session with { Workout = PlanSession.Tidy(session.Workout) })];
    }

    /// <summary>The week of the plan a day falls in for someone who started on <paramref name="startMonday"/> (1 to <see cref="Weeks"/>), or none.</summary>
    public int? WeekOf(DateOnly startMonday, DateOnly day)
    {
        int days = day.DayNumber - startMonday.DayNumber;
        if (days < 0)
        {
            return null;
        }

        int week = (days / 7) + 1;
        return week <= Weeks ? week : null;
    }

    /// <summary>The sessions of a day for someone who started on <paramref name="startMonday"/>, in the order the coach wrote them.</summary>
    public IReadOnlyList<PlanSession> SessionsOn(DateOnly startMonday, DateOnly day)
        => WeekOf(startMonday, day) is int week
            ? [.. _sessions.Where(session => session.Week == week && session.Day == DayNumberOf(day))]
            : [];

    /// <summary>1 Monday … 7 Sunday.</summary>
    public static int DayNumberOf(DateOnly day) => ((int)day.DayOfWeek + 6) % 7 + 1;
}

/// <summary>A session of a plan: its week (1 on), its day (1 Monday … 7 Sunday) and the workout, written as a WOD is (its title is the session's).</summary>
public sealed record PlanSession(int Week, int Day, WodInput Workout)
{
    /// <summary>A session is not a WOD of the box: no kind, no rule for attempts, no hidden ranking.</summary>
    internal static WodInput Tidy(WodInput workout)
        => workout with
        {
            Title = workout.Title?.Trim(),
            Description = string.IsNullOrWhiteSpace(workout.Description) ? null : workout.Description.Trim(),
            Kind = WodKind.Extra,
            Attempts = WodAttempts.Best,
            HideRanking = false,
        };
}

/// <summary>An athlete following a plan from a Monday on.</summary>
public sealed class PlanEnrollment
{
    /// <summary>How far back or ahead of today an athlete can say they start.</summary>
    public const int FurthestStartInWeeks = 12;

    private PlanEnrollment()
    {
    }

    public Guid PlanId { get; private set; }

    public Guid UserId { get; private set; }

    public DateOnly StartMonday { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    public static bool CanStartOn(DateOnly startMonday, DateOnly today)
        => startMonday.DayOfWeek == DayOfWeek.Monday && Math.Abs(startMonday.DayNumber - today.DayNumber) <= FurthestStartInWeeks * 7;

    public static PlanEnrollment Join(Guid planId, Guid userId, DateOnly startMonday, DateTimeOffset now)
    {
        if (startMonday.DayOfWeek != DayOfWeek.Monday)
        {
            throw new ArgumentException("A plan starts on a Monday.", nameof(startMonday));
        }

        return new PlanEnrollment { PlanId = planId, UserId = userId, StartMonday = startMonday, JoinedAt = now };
    }

    public void StartOn(DateOnly startMonday)
    {
        if (startMonday.DayOfWeek != DayOfWeek.Monday)
        {
            throw new ArgumentException("A plan starts on a Monday.", nameof(startMonday));
        }

        StartMonday = startMonday;
    }
}

public sealed record PlanInput(string Name, string? Description, int Weeks, IReadOnlyList<PlanSession> Sessions);
