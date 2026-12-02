using ErgApp.Application.Cloud;

namespace ErgApp.App.ManualEntry;

/// <summary>
/// The box's WOD the next result typed in by hand is for, chosen on the WOD's page. The form takes it once, so a
/// result typed in later from the history is the athlete's own again.
/// </summary>
public sealed class ManualTarget
{
    private (CloudWod Wod, bool Scaled)? _next;

    public void Set(CloudWod wod, bool scaled)
    {
        ArgumentNullException.ThrowIfNull(wod);
        _next = (wod, scaled);
    }

    public (CloudWod Wod, bool Scaled)? Take()
    {
        (CloudWod Wod, bool Scaled)? next = _next;
        _next = null;
        return next;
    }
}
