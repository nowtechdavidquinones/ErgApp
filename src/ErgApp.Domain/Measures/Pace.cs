namespace ErgApp.Domain.Measures;

public readonly record struct Pace
{
    private Pace(TimeSpan time, Distance referenceDistance)
    {
        Time = time;
        ReferenceDistance = referenceDistance;
    }

    public TimeSpan Time { get; }

    public Distance ReferenceDistance { get; }

    public static Pace? Calculate(Distance distance, TimeSpan elapsedTime, Distance referenceDistance)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsedTime, TimeSpan.Zero);
        if (referenceDistance == Distance.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(referenceDistance), referenceDistance, "The reference distance must be longer than zero.");
        }

        if (distance == Distance.Zero)
        {
            return null;
        }

        TimeSpan time = elapsedTime * referenceDistance.Meters / distance.Meters;
        return new Pace(time, referenceDistance);
    }
}
