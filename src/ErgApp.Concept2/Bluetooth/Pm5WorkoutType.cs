namespace ErgApp.Concept2.Bluetooth;

/// <summary>Workout type as the PM5 reports it in the general status (Appendix A).</summary>
public enum Pm5WorkoutType : byte
{
    JustRowNoSplits = 0,
    JustRowSplits = 1,
    FixedDistanceNoSplits = 2,
    FixedDistanceSplits = 3,
    FixedTimeNoSplits = 4,
    FixedTimeSplits = 5,
    FixedTimeInterval = 6,
    FixedDistanceInterval = 7,
    VariableInterval = 8,
    VariableUndefinedRestInterval = 9,
    FixedCalorie = 10,
    FixedWattMinutes = 11,
    FixedCaloriesInterval = 12,
}
