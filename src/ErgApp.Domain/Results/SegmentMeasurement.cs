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

    public SegmentDetails Details { get; init; } = SegmentDetails.None;

    /// <summary>For a station off the machines: the repetitions done, when the athlete said so (the last station at the cap).</summary>
    public int? Repetitions { get; init; }

    /// <summary>The splits the monitor reported, in order; empty when the piece had none.</summary>
    public IReadOnlyList<SplitMeasurement> Splits { get; init; } = [];

    /// <summary>Two measurements are the same when every figure and every split is.</summary>
    public bool Equals(SegmentMeasurement? other)
        => other is not null
            && Distance == other.Distance
            && ElapsedTime == other.ElapsedTime
            && Calories == other.Calories
            && AverageStrokeRate == other.AverageStrokeRate
            && AverageWatts == other.AverageWatts
            && AverageHeartRate == other.AverageHeartRate
            && Details == other.Details
            && Repetitions == other.Repetitions
            && Splits.SequenceEqual(other.Splits);

    public override int GetHashCode() => HashCode.Combine(Distance, ElapsedTime, Calories, AverageStrokeRate, AverageWatts, AverageHeartRate, Details, Splits.Count);

    /// <summary>Meters per stroke, when the monitor counted the strokes.</summary>
    public double? DistancePerStroke => Details.StrokeCount is int strokes && Distance.Meters > 0 ? (double)Distance.Meters / strokes : null;

    public static SegmentMeasurement ForManualActivity(TimeSpan elapsedTime, int? repetitions = null)
    {
        return new SegmentMeasurement(Distance.Zero, elapsedTime, calories: 0, averageStrokeRate: 0, averageWatts: 0, averageHeartRate: null) { Repetitions = repetitions };
    }
}
