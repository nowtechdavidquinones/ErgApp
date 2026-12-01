using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.CompletedWorkouts;

/// <summary>One time a workout was done, with how it compares to the time before and to the best.</summary>
public sealed record Attempt(CompletedWorkout Workout, bool IsBest, TimeSpan? ChangeFromPrevious);

/// <summary>What the history says beyond the list: the run of active days, and every time the same workout was done.</summary>
public static class HistoryInsights
{
    /// <summary>Days in a row with a workout, ending today (or yesterday, while today has none yet).</summary>
    public static int Streak(IEnumerable<DateOnly> activeDays, DateOnly today)
    {
        HashSet<DateOnly> days = [.. activeDays];
        DateOnly day = days.Contains(today) ? today : today.AddDays(-1);
        int streak = 0;
        while (days.Contains(day))
        {
            streak++;
            day = day.AddDays(-1);
        }

        return streak;
    }

    /// <summary>
    /// Every time this workout was done, oldest first: the same plan (repeated, saved, the WOD) or one with the same
    /// segments and scoring. The best by score is marked; the change is in time when both were finished.
    /// </summary>
    public static IReadOnlyList<Attempt> SameWorkout(CompletedWorkout workout, IEnumerable<CompletedWorkout> all)
    {
        ArgumentNullException.ThrowIfNull(workout);
        ArgumentNullException.ThrowIfNull(all);
        string signature = Signature(workout.Plan);
        List<CompletedWorkout> same = [.. all
            .Append(workout)
            .DistinctBy(other => other.Id)
            .Where(other => other.Plan.Id == workout.Plan.Id || Signature(other.Plan) == signature)
            .OrderBy(other => other.StartedAt)];
        CompletedWorkout best = same.OrderBy(other => other.Score, WorkoutScore.BestFirst).ThenBy(other => other.StartedAt).First();
        List<Attempt> attempts = [];
        for (int index = 0; index < same.Count; index++)
        {
            CompletedWorkout current = same[index];
            CompletedWorkout? previous = index > 0 ? same[index - 1] : null;
            TimeSpan? change = previous is not null && current.Score.IsFinished && previous.Score.IsFinished ? current.Score.Time - previous.Score.Time : null;
            attempts.Add(new Attempt(current, current.Id == best.Id, change));
        }

        return attempts;
    }

    /// <summary>What makes two plans the same work: scoring, rounds and each segment's activity and target.</summary>
    public static string Signature(WorkoutPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return string.Join(
            "|",
            new[] { plan.Scoring.GetType().Name, plan.Segments.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) }
                .Concat(plan.Segments.Select(segment => $"{segment.Activity}:{segment.Target}")));
    }
}
