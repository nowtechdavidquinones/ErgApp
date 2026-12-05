using ErgApp.Application.Cloud;

namespace ErgApp.App.Admin;

/// <summary>What the coach picked in a list, handed to the page that edits it.</summary>
public sealed class AdminSelection
{
    public Guid BoxId { get; set; }

    /// <summary>The WOD being changed; empty for a new one.</summary>
    public CloudWod? Wod { get; set; }

    /// <summary>The day a new WOD is for.</summary>
    public DateOnly Day { get; set; }

    /// <summary>The challenge being changed; empty for a new one.</summary>
    public CloudChallenge? Challenge { get; set; }

    /// <summary>The box's choice for new WODs and challenges: their ranking hidden from athletes until they close.</summary>
    public bool HidesRankingsByDefault { get; set; }

    /// <summary>The challenge editor sets up a global challenge for every box (a platform admin), not one of the box.</summary>
    public bool EditsGlobalChallenge { get; set; }

    /// <summary>The athlete whose history in the box the coach opened, with their name.</summary>
    public (Guid UserId, string Name)? Athlete { get; set; }
}
