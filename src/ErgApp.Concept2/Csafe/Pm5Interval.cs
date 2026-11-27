namespace ErgApp.Concept2.Csafe;

/// <summary>One interval of a variable interval workout: its work and the rest that follows it.</summary>
public readonly record struct Pm5Interval
{
    private Pm5Interval(Pm5IntervalKind kind, uint duration, TimeSpan rest)
    {
        if (rest < TimeSpan.Zero || rest.TotalSeconds > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(rest), rest, "A rest goes from 0 to 65,535 seconds.");
        }

        Kind = kind;
        Duration = duration;
        Rest = TimeSpan.FromSeconds(Math.Round(rest.TotalSeconds, MidpointRounding.AwayFromZero));
    }

    public Pm5IntervalKind Kind { get; }

    /// <summary>Meters, hundredths of a second or calories, as the PM5 takes them.</summary>
    public uint Duration { get; }

    public TimeSpan Rest { get; }

    public static Pm5Interval OfDistance(int meters, TimeSpan rest = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(meters);
        return new Pm5Interval(Pm5IntervalKind.Distance, (uint)meters, rest);
    }

    public static Pm5Interval OfTime(TimeSpan duration, TimeSpan rest = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        return new Pm5Interval(Pm5IntervalKind.Time, checked((uint)Math.Round(duration.TotalMilliseconds / 10, MidpointRounding.AwayFromZero)), rest);
    }

    public static Pm5Interval OfCalories(int calories, TimeSpan rest = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(calories);
        return new Pm5Interval(Pm5IntervalKind.Calories, (uint)calories, rest);
    }
}

/// <summary>The interval types of CSAFE_PM_SET_INTERVALTYPE that a defined-rest interval can have.</summary>
public enum Pm5IntervalKind : byte
{
    Time = 0,
    Distance = 1,
    Calories = 6,
}
