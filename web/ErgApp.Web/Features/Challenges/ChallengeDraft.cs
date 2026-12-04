using System.Globalization;

using ErgApp.Contracts.V1.Challenges;
using ErgApp.Contracts.V1.Results;
using ErgApp.Web.Resources;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Challenges;

/// <summary>
/// A challenge being written, as in the app: a name, the days it runs, what counts (meters, calories or time on the
/// chosen machines) and an optional goal per athlete (hours, for time). It becomes the same request the app sends.
/// </summary>
public sealed class ChallengeDraft
{
    public Guid? Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateOnly FirstDay { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    public DateOnly LastDay { get; set; } = DateOnly.FromDateTime(DateTime.Today).AddDays(6);

    public string Metric { get; set; } = ChallengeMetrics.Meters;

    public HashSet<string> Machines { get; } = [ResultMachines.Row, ResultMachines.Ski, ResultMachines.Bike];

    /// <summary>In the challenge's unit: meters, calories, or hours for time.</summary>
    public string Goal { get; set; } = string.Empty;

    public bool HideRanking { get; set; }

    /// <summary>Once started, only the name, the notes and a later end can change (the server keeps to that).</summary>
    public bool HasStarted { get; set; }

    public static ChallengeDraft From(ChallengeResponse challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        ChallengeDraft draft = new()
        {
            Id = challenge.Id,
            Name = challenge.Name,
            Description = challenge.Description,
            FirstDay = challenge.FirstDay,
            LastDay = challenge.LastDay,
            Metric = challenge.Metric,
            Goal = challenge.Goal is long goal ? GoalText(goal, challenge.Metric) : string.Empty,
            HideRanking = challenge.HideRanking,
            HasStarted = challenge.FirstDay <= DateOnly.FromDateTime(DateTime.Today),
        };
        draft.Machines.Clear();
        draft.Machines.UnionWith(challenge.Machines);
        return draft;
    }

    public void Toggle(string machine)
    {
        if (!Machines.Remove(machine))
        {
            Machines.Add(machine);
        }
    }

    /// <summary>The quick periods of the app's editor.</summary>
    public void ThisWeek()
    {
        DateOnly monday = Wods.WeekPlanner.MondayOf(Today);
        Period(monday, monday.AddDays(6));
    }

    public void ThisMonth() => Period(new DateOnly(Today.Year, Today.Month, 1), new DateOnly(Today.Year, Today.Month, 1).AddMonths(1).AddDays(-1));

    public void NextDays(int days) => Period(Today, Today.AddDays(days - 1));

    public void ThisYear() => Period(new DateOnly(Today.Year, 1, 1), new DateOnly(Today.Year, 12, 31));

    public bool TryBuild(out ChallengeRequest? request, out string? problem)
    {
        request = null;
        problem = null;
        if (string.IsNullOrWhiteSpace(Name))
        {
            problem = WebTexts.ChallengeNeedsName;
            return false;
        }

        if (Machines.Count == 0)
        {
            problem = WebTexts.ChallengeNeedsMachine;
            return false;
        }

        if (LastDay < FirstDay)
        {
            problem = WebTexts.ChallengeLastBeforeFirst;
            return false;
        }

        long? goal = null;
        if (Goal.Trim().Length > 0)
        {
            if (!double.TryParse(Goal.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || value <= 0)
            {
                problem = WebTexts.AdminBadGoal;
                return false;
            }

            goal = Metric == ChallengeMetrics.Time ? (long)Math.Round(value * 3_600_000) : (long)Math.Round(value);
        }

        request = new ChallengeRequest(
            Name.Trim(),
            string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
            FirstDay,
            LastDay,
            Metric,
            [.. new[] { ResultMachines.Row, ResultMachines.Ski, ResultMachines.Bike }.Where(Machines.Contains)],
            goal,
            HideRanking);
        return true;
    }

    /// <summary>A total in the challenge's unit, as the app writes it.</summary>
    public static string Total(long total, string metric) => metric switch
    {
        ChallengeMetrics.Calories => $"{total.ToString("N0", CultureInfo.CurrentCulture)} cal",
        ChallengeMetrics.Time => TimeSpan.FromMilliseconds(total) is var time && time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{(int)time.TotalMinutes}:{time.Seconds:00}",
        _ => $"{total.ToString("N0", CultureInfo.CurrentCulture)} m",
    };

    public static string MetricName(string metric) => metric switch
    {
        ChallengeMetrics.Calories => WebTexts.AdminMetricCalories,
        ChallengeMetrics.Time => WebTexts.AdminMetricTime,
        _ => WebTexts.AdminMetricMeters,
    };

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private static string GoalText(long goal, string metric)
        => metric == ChallengeMetrics.Time
            ? (goal / 3_600_000.0).ToString("0.##", CultureInfo.InvariantCulture)
            : goal.ToString(CultureInfo.InvariantCulture);

    private void Period(DateOnly first, DateOnly last)
    {
        FirstDay = first;
        LastDay = last;
    }
}
