namespace ErgApp.Domain.Measures;

/// <summary>
/// Five heart rate zones by share of the maximum, the usual split: 1 under 60 %, 2 from 60 %, 3 from 70 %, 4 from 80 %
/// and 5 from 90 %. Without a known maximum, it is estimated as 220 minus the age.
/// </summary>
public static class HeartRateZones
{
    public const int Count = 5;
    public const int LowestMaximum = 120;
    public const int HighestMaximum = 230;

    private static readonly double[] s_floors = [0, 0.6, 0.7, 0.8, 0.9];

    /// <summary>The zone, 1 to 5, of a heart rate against that maximum.</summary>
    public static int ZoneOf(int heartRate, int maximum)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximum);
        double share = (double)heartRate / maximum;
        int zone = 1;
        for (int index = 1; index < s_floors.Length; index++)
        {
            if (share >= s_floors[index])
            {
                zone = index + 1;
            }
        }

        return zone;
    }

    /// <summary>The usual estimate from the age, kept within sensible bounds.</summary>
    public static int EstimatedMaximum(int age) => Math.Clamp(220 - age, LowestMaximum, HighestMaximum);

    public static bool IsSensibleMaximum(int maximum) => maximum is >= LowestMaximum and <= HighestMaximum;
}
