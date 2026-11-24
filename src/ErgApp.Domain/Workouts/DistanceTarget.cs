using ErgApp.Domain.Measures;

namespace ErgApp.Domain.Workouts;

public sealed record DistanceTarget : SegmentTarget
{
    public DistanceTarget(Distance distance)
    {
        if (distance == Distance.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(distance), distance, "A distance target must be longer than zero.");
        }

        Distance = distance;
    }

    public Distance Distance { get; }
}
