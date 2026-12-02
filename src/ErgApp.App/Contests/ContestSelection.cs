using ErgApp.Application.Cloud;

namespace ErgApp.App.Contests;

/// <summary>The contest between friends the next page shows, or edits (none: a new one).</summary>
public sealed class ContestSelection
{
    public CloudContest? Current { get; set; }

    public CloudContest? Editing { get; set; }

    /// <summary>The editor sets up a global WOD for every box (a platform admin), not a contest between friends.</summary>
    public bool EditsGlobal { get; set; }
}
