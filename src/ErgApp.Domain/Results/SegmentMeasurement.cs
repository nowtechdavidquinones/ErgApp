using ErgApp.Domain.Measures;

namespace ErgApp.Domain.Results;

public sealed record SegmentMeasurement
{
    public SegmentMeasurement(
        Distance distance,
        TimeSpan elapsedTime,
        int calories,
        int averageStrokeRate,
        int averageWatts,
        int? averageHeartRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(elapsedTime, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegative(calories);
        ArgumentOutOfRangeException.ThrowIfNegative(averageStrokeRate);
        ArgumentOutOfRangeException.ThrowIfNegative(averageWatts);
        if (averageHeartRate is not null)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(averageHeartRate.Value, nameof(averageHeartRate));
        }

        Distance = distance;
        ElapsedTime = elapsedTime;
        Calories = calories;
        AverageStrokeRate = averageStrokeRate;
        AverageWatts = averageWatts;
        AverageHeartRate = averageHeartRate;
    }

    public Distance Distance { get; }

    public TimeSpan ElapsedTime { get; }

    public int Calories { get; }

    public int AverageStrokeRate { get; }

    public int AverageWatts { get; }

    public int? AverageHeartRate { get; }

    public static SegmentMeasurement ForManualActivity(TimeSpan elapsedTime)
    {
        return new SegmentMeasurement(Distance.Zero, elapsedTime, calories: 0, averageStrokeRate: 0, averageWatts: 0, averageHeartRate: null);
    }
}
