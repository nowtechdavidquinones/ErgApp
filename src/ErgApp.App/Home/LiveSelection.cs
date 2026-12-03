using ErgApp.Application.Cloud;

namespace ErgApp.App.Home;

/// <summary>The box's live session the athlete joined from Home, handed to the WOD it goes with.</summary>
public sealed class LiveSelection
{
    public CloudLiveState? Current { get; set; }

    /// <summary>The live session for this WOD, if the athlete joined one.</summary>
    public CloudLiveState? For(Guid wodId) => Current?.WodId == wodId ? Current : null;
}
