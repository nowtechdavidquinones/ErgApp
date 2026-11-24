namespace ErgApp.Domain.Measures;

public readonly record struct Distance : IComparable<Distance>
{
    public static readonly Distance Zero = new(0);

    private Distance(int meters)
    {
        Meters = meters;
    }

    public int Meters { get; }

    public static Distance FromMeters(int meters)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(meters);
        return new Distance(meters);
    }

    public static Distance operator +(Distance left, Distance right)
    {
        return new Distance(left.Meters + right.Meters);
    }

    public static bool operator <(Distance left, Distance right)
    {
        return left.CompareTo(right) < 0;
    }

    public static bool operator <=(Distance left, Distance right)
    {
        return left.CompareTo(right) <= 0;
    }

    public static bool operator >(Distance left, Distance right)
    {
        return left.CompareTo(right) > 0;
    }

    public static bool operator >=(Distance left, Distance right)
    {
        return left.CompareTo(right) >= 0;
    }

    public int CompareTo(Distance other)
    {
        return Meters.CompareTo(other.Meters);
    }

    public override string ToString()
    {
        return $"{Meters} m";
    }
}
