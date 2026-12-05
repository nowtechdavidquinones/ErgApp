using ErgApp.Domain.Results;

namespace ErgApp.Application.CompletedWorkouts;

/// <summary>One week of training, Monday to Sunday: how many workouts, metres and time on the machines.</summary>
public sealed record TrainingWeek(DateOnly Monday, int Workouts, int Meters, TimeSpan Time);

/// <summary>How much the athlete trains week by week, to see the trend over the last months.</summary>
public static class TrainingVolume
{
    /// <summary>The last <paramref name="weeks"/> weeks up to the one with <paramref name="today"/>, oldest first, empty weeks included.</summary>
    public static IReadOnlyList<TrainingWeek> Weekly(IEnumerable<CompletedWorkout> workouts, DateOnly today, int weeks, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(workouts);
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(weeks);
        DateOnly thisMonday = MondayOf(today);
        DateOnly first = thisMonday.AddDays(-7 * (weeks - 1));
        Dictionary<DateOnly, (int Workouts, int Meters, TimeSpan Time)> byWeek = [];
        foreach (CompletedWorkout workout in workouts)
        {
            DateOnly day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(workout.StartedAt, zone).DateTime);
            DateOnly monday = MondayOf(day);
            if (monday < first || monday > thisMonday)
            {
                continue;
            }

            (int count, int meters, TimeSpan time) = byWeek.GetValueOrDefault(monday);
            int workoutMeters = workout.Results.Where(result => result.Machine is not null).Sum(result => result.Measurement.Distance.Meters);
            TimeSpan workoutTime = workout.Results.Where(result => result.Machine is not null).Aggregate(TimeSpan.Zero, (sum, result) => sum + result.Measurement.ElapsedTime);
            byWeek[monday] = (count + 1, meters + workoutMeters, time + workoutTime);
        }

        return [.. Enumerable.Range(0, weeks).Select(index =>
        {
            DateOnly monday = first.AddDays(7 * index);
            (int count, int meters, TimeSpan time) = byWeek.GetValueOrDefault(monday);
            return new TrainingWeek(monday, count, meters, time);
        })];
    }

    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
}
