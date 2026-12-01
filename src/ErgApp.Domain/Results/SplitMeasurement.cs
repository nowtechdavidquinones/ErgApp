using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;

namespace ErgApp.Domain.Results;

/// <summary>
/// One split of a piece programmed with splits, as the monitor reports it when the split ends. Anything it did not
/// report stays empty, never zero.
/// </summary>
public sealed record SplitMeasurement
{
    public SplitMeasurement(int number, Distance distance, TimeSpan elapsedTime, int? averageStrokeRate = null, int? averageWatts = null, int? calories = null, int? heartRate = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(elapsedTime, TimeSpan.Zero);
        Number = number;
        Distance = distance;
        ElapsedTime = elapsedTime;
        AverageStrokeRate = averageStrokeRate is > 0 ? averageStrokeRate : null;
        AverageWatts = averageWatts is > 0 ? averageWatts : null;
        Calories = calories is >= 0 ? calories : null;
        HeartRate = heartRate is > 0 and < 255 ? heartRate : null;
    }

    public int Number { get; }

    public Distance Distance { get; }

    public TimeSpan ElapsedTime { get; }

    public int? AverageStrokeRate { get; }

    public int? AverageWatts { get; }

    public int? Calories { get; }

    public int? HeartRate { get; }

    public Pace? PaceOn(MachineType machine) => Pace.Calculate(Distance, ElapsedTime, machine.PaceReferenceDistance());
}
