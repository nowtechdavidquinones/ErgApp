using ErgApp.Domain.Measures;

namespace ErgApp.Application.Ergs;

public sealed record ErgSample
{
    public ErgSample(TimeSpan elapsedTime, Distance distance, int strokeRate, int watts, int? heartRate, double? currentSpeedMetersPerSecond = null, int? calories = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsedTime, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegative(strokeRate);
        ArgumentOutOfRangeException.ThrowIfNegative(watts);
        if (heartRate is not null)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(heartRate.Value, nameof(heartRate));
        }

        ElapsedTime = elapsedTime;
        Distance = distance;
        StrokeRate = strokeRate;
        Watts = watts;
        HeartRate = heartRate;
        CurrentSpeedMetersPerSecond = currentSpeedMetersPerSecond is > 0 ? currentSpeedMetersPerSecond : null;
        Calories = calories is >= 0 ? calories : null;
    }

    public TimeSpan ElapsedTime { get; }

    public Distance Distance { get; }

    public int StrokeRate { get; }

    public int Watts { get; }

    public int? HeartRate { get; }

    /// <summary>Speed right now, as the monitor reports it; the current pace comes from it. Null when unknown or standing still.</summary>
    public double? CurrentSpeedMetersPerSecond { get; }

    public int? Calories { get; }

    /// <summary>Strokes so far in the segment, when the monitor counts them.</summary>
    public int? StrokeCount { get; init; }

    public int? DragFactor { get; init; }

    /// <summary>The monitor's projection of the time a distance piece will take; none when it does not project.</summary>
    public TimeSpan? ProjectedTime { get; init; }

    /// <summary>The monitor's projection of the distance a timed piece will cover; none when it does not project.</summary>
    public int? ProjectedDistanceMeters { get; init; }

    /// <summary>How the last stroke went (drive length and force), when the monitor sends it.</summary>
    public StrokeMetrics? Stroke { get; init; }

    /// <summary>The shape of the last drive, when the monitor sends it.</summary>
    public ForceCurve? ForceCurve { get; init; }

    /// <summary>The same sample with a heart rate from a strap or watch, when the monitor sent none.</summary>
    public ErgSample WithHeartRate(int heartRate) => HeartRate is not null ? this : new ErgSample(ElapsedTime, Distance, StrokeRate, Watts, heartRate, CurrentSpeedMetersPerSecond, Calories)
    {
        StrokeCount = StrokeCount,
        DragFactor = DragFactor,
        ProjectedTime = ProjectedTime,
        ProjectedDistanceMeters = ProjectedDistanceMeters,
        Stroke = Stroke,
        ForceCurve = ForceCurve,
    };
}
