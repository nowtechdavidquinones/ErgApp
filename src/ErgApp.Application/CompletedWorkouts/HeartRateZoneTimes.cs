using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;

namespace ErgApp.Application.CompletedWorkouts;

/// <summary>
/// How long a workout spent in each of the five heart rate zones, from the pulse the phone kept about once a second in
/// each segment. A gap longer than <see cref="LongestStep"/> (the strap dropped out) counts only that long, so a lost
/// signal does not fill a zone.
/// </summary>
public static class HeartRateZoneTimes
{
    public static readonly TimeSpan LongestStep = TimeSpan.FromSeconds(5);

    /// <summary>Five times, zone 1 first; empty when the workout has no pulse to go by.</summary>
    public static IReadOnlyList<TimeSpan> Of(CompletedWorkout workout, int maximumHeartRate)
    {
        ArgumentNullException.ThrowIfNull(workout);
        if (!HeartRateZones.IsSensibleMaximum(maximumHeartRate))
        {
            return [];
        }

        TimeSpan[] times = new TimeSpan[HeartRateZones.Count];
        bool any = false;
        foreach (SegmentResult result in workout.Results)
        {
            IReadOnlyList<TracePoint> points = result.Trace?.Points ?? [];
            for (int index = 0; index < points.Count; index++)
            {
                if (points[index].HeartRate is not int heartRate || heartRate <= 0)
                {
                    continue;
                }

                TimeSpan step = index + 1 < points.Count ? points[index + 1].At - points[index].At : TimeSpan.FromSeconds(1);
                if (step <= TimeSpan.Zero)
                {
                    continue;
                }

                times[HeartRateZones.ZoneOf(heartRate, maximumHeartRate) - 1] += step < LongestStep ? step : LongestStep;
                any = true;
            }
        }

        return any ? times : [];
    }
}
