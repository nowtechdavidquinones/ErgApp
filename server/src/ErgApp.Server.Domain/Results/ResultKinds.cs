namespace ErgApp.Server.Domain.Results;

/// <summary>The Concept2 machine a segment was done on.</summary>
public enum ErgMachine
{
    Row = 0,
    Ski = 1,
    Bike = 2,
}

/// <summary>Where the numbers come from: read from the monitor by the app, or typed in by hand from its screen.</summary>
public enum ResultOrigin
{
    Monitor = 0,
    Manual = 1,
}

/// <summary>How the workout is scored, as it was planned.</summary>
public enum ResultScoring
{
    /// <summary>Every segment, as fast as possible.</summary>
    ForTime = 0,

    /// <summary>Every segment with rests that do not count.</summary>
    Intervals = 1,

    /// <summary>As much work as possible before the time cap.</summary>
    Amrap = 2,

    /// <summary>No plan: whatever was done counts.</summary>
    Free = 3,
}

/// <summary>What a segment was meant to reach.</summary>
public enum SegmentTargetKind
{
    None = 0,
    Meters = 1,
    Time = 2,
    Calories = 3,
}

/// <summary>Whether a coach must check the result before it counts in the box.</summary>
public enum ResultReview
{
    /// <summary>Read from the monitor, or not shared with a box.</summary>
    NotNeeded = 0,
    Pending = 1,
    Approved = 2,
    Rejected = 3,
}
