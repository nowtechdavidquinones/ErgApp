using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Machines;

/// <summary>What a Concept2 monitor accepts for a programmed piece; it refuses anything outside these limits.</summary>
public static class ErgTargetLimits
{
    public const int MinimumMeters = 100;
    public const int MaximumMeters = 50_000;
    public const int MaximumBikeMeters = 100_000;
    public const int MaximumCalories = 999;
    public const int MaximumSplits = 50;

    public static readonly TimeSpan MinimumTime = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan MaximumTime = new(9, 59, 59);

    public static int MaximumMetersOn(MachineType machine) => machine == MachineType.BikeErg ? MaximumBikeMeters : MaximumMeters;

    /// <summary>The highest target cadence that makes sense, as in ErgZone: strokes on the rower, pulls on the ski, revolutions on the bike.</summary>
    public static int MaximumStrokeRateOn(MachineType machine) => machine switch
    {
        MachineType.BikeErg => 150,
        MachineType.SkiErg => 100,
        _ => 60,
    };

    /// <summary>
    /// A split for a piece, per Table 19 of the specification: at least 0:20 or 100 m, no longer than the piece and no more than 50
    /// of them. Calories have no minimum in the specification; one calorie is the smallest.
    /// </summary>
    public static bool AllowsSplit(SegmentTarget target, SegmentTarget split)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(split);
        return (target, split) switch
        {
            (DistanceTarget whole, DistanceTarget part) => part.Distance.Meters >= MinimumMeters && part.Distance.Meters <= whole.Distance.Meters && Count(whole.Distance.Meters, part.Distance.Meters) <= MaximumSplits,
            (TimeTarget whole, TimeTarget part) => part.Duration >= MinimumTime && part.Duration <= whole.Duration && Count(whole.Duration.Ticks, part.Duration.Ticks) <= MaximumSplits,
            (CaloriesTarget whole, CaloriesTarget part) => part.Calories >= 1 && part.Calories <= whole.Calories && Count(whole.Calories, part.Calories) <= MaximumSplits,
            _ => false,
        };
    }

    /// <summary>
    /// The split used when none is chosen: 500 m (1000 m on the bike), 1:00 up to 10 min and 5:00 beyond, a fifth of the calories;
    /// never more than 50 splits nor shorter than the minimum. A piece too short to split has a single split.
    /// </summary>
    public static SegmentTarget AutomaticSplitFor(SegmentTarget target, MachineType machine)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target switch
        {
            DistanceTarget whole => new DistanceTarget(Distance.FromMeters(Fit(whole.Distance.Meters, machine == MachineType.BikeErg ? 1000 : 500, MinimumMeters, step: 100))),
            TimeTarget whole => new TimeTarget(TimeSpan.FromSeconds(Fit((int)whole.Duration.TotalSeconds, whole.Duration <= TimeSpan.FromMinutes(10) ? 60 : 300, (int)MinimumTime.TotalSeconds, step: 60))),
            CaloriesTarget whole => new CaloriesTarget(Fit(whole.Calories, Math.Max(1, whole.Calories / 5), 1, step: 1)),
            _ => target,
        };
    }

    private static long Count(long whole, long part) => (whole + part - 1) / part;

    private static int Fit(int whole, int preferred, int minimum, int step)
    {
        if (whole <= minimum)
        {
            return whole;
        }

        int split = Math.Max(preferred, minimum);
        while (Count(whole, split) > MaximumSplits)
        {
            split += step;
        }

        return Math.Min(split, whole);
    }

    public static bool Allows(MachineType machine, SegmentTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target switch
        {
            DistanceTarget distance => distance.Distance.Meters >= MinimumMeters && distance.Distance.Meters <= MaximumMetersOn(machine),
            TimeTarget time => time.Duration >= MinimumTime && time.Duration <= MaximumTime,
            CaloriesTarget calories => calories.Calories is >= 1 and <= MaximumCalories,
            _ => true,
        };
    }
}
