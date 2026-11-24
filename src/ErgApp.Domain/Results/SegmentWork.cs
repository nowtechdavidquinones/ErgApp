using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Results;

public readonly record struct SegmentWork(int Amount, WorkUnit Unit)
{
    public static SegmentWork None { get; } = new(0, WorkUnit.Meters);

    public static SegmentWork Of(SegmentResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return result.Segment.Target is CaloriesTarget
            ? new SegmentWork(result.Measurement.Calories, WorkUnit.Calories)
            : new SegmentWork(result.Measurement.Distance.Meters, WorkUnit.Meters);
    }
}
