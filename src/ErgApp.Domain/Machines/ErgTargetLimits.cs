using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Machines;

/// <summary>What a Concept2 monitor accepts for a programmed piece; it refuses anything outside these limits.</summary>
public static class ErgTargetLimits
{
    public const int MinimumMeters = 100;
    public const int MaximumMeters = 50_000;
    public const int MaximumBikeMeters = 100_000;
    public const int MaximumCalories = 9_999;

    public static readonly TimeSpan MinimumTime = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan MaximumTime = new(9, 59, 59);

    public static int MaximumMetersOn(MachineType machine) => machine == MachineType.BikeErg ? MaximumBikeMeters : MaximumMeters;

    public static bool Allows(MachineType machine, SegmentTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target switch
        {
            DistanceTarget distance => distance.Distance.Meters >= MinimumMeters && distance.Distance.Meters <= MaximumMetersOn(machine),
            TimeTarget time => time.Duration >= MinimumTime && time.Duration <= MaximumTime,
            CaloriesTarget calories => calories.Calories <= MaximumCalories,
            _ => true,
        };
    }
}
